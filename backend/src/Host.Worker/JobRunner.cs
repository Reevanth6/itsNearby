using System.Diagnostics;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// Runs background jobs from one queue of platform.jobs (ARC-04.6, ARC-04.7), one at a time; the worker starts as
/// many runners for a queue as its concurrency (<see cref="JobQueues"/>):
/// - Lease: a short transaction moves one due job (QUEUED and due, or RUNNING with an expired lease) to RUNNING
///   with locked_by/locked_until, using FOR UPDATE SKIP LOCKED so worker replicas share the queue. Only types this
///   worker has handlers for are leased, so during a rolling deploy an older worker leaves new types alone.
/// - Run: the handler's writes and the SUCCEEDED status commit in one transaction, and only while this worker still
///   holds the lease. If another worker reclaimed it, the handler's writes roll back (fencing).
/// - Failure: back off min(2^attempts × 5 s, 30 min) plus jitter (ARC-04.5); after max_attempts the job is DEAD and
///   is copied to platform.dead_letters. A job reclaimed after its last attempt's lease expired (a crash, or a run
///   longer than the lease) is DEAD too, so it can't be reclaimed forever.
/// Lease renewal (every 30 s, ARC-04.6) arrives with the first long-running job type; today's jobs take milliseconds.
/// </summary>
public sealed class JobRunner(string queue, NpgsqlDataSource dataSource, IEnumerable<IJobHandler> handlers,
    IClock clock, IIdGenerator ids, JobMetrics metrics, ILogger<JobRunner> logger) : BackgroundService
{
    internal static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);
    private const double BackoffBaseSeconds = 5;
    private const double MaxBackoffSeconds = 1800;
    internal const int MaxJitterSeconds = 5;
    internal const int MaxStoredErrorLength = 1000;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly PollPacer _pacer = new(logger, $"Job run on queue '{queue}'", PollInterval);

    /// <summary>The clock of the waits between polls; tests replace it.</summary>
    internal TimeProvider WaitTimeProvider { get; init; } = TimeProvider.System;

    internal string WorkerId { get; } = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var handlersByType = handlers.ToDictionary(handler => handler.JobType);
        while (!stoppingToken.IsCancellationRequested)
        {
            // Drain while jobs are due; sleep only when the queue is empty or the run failed.
            if (!await RunSafelyAsync(handlersByType, stoppingToken))
                await _pacer.WaitForNextPollAsync(WaitTimeProvider, stoppingToken);
        }
    }

    /// <summary>
    /// Runs one job and never throws: a database outage or a shutdown must not crash the worker. False when no
    /// job ran. After a failure the next run waits longer (<see cref="PollPacer"/>).
    /// </summary>
    internal async Task<bool> RunSafelyAsync(IReadOnlyDictionary<string, IJobHandler> handlersByType,
        CancellationToken stoppingToken)
    {
        try
        {
            var hasRun = await RunNextAsync(handlersByType, stoppingToken);
            _pacer.RecordSuccess();
            return hasRun;
        }
        catch (OperationCanceledException)
        {
            // Shutdown: a leased job keeps its lease until it expires, then another worker reclaims it.
            logger.LogInformation("Job run cancelled");
            return false;
        }
        catch (Exception exception)
        {
            _pacer.RecordFailure(exception);
            return false;
        }
    }

    /// <summary>
    /// Leases and runs the next due job. Internal so integration tests can run one deterministic step.
    /// </summary>
    internal async Task<bool> RunNextAsync(IReadOnlyDictionary<string, IJobHandler> handlersByType,
        CancellationToken ct)
    {
        var job = await LeaseAsync(handlersByType.Keys.ToArray(), ct);
        // ST-082 (A-2): an empty poll makes no span; a job's span links to the request that queued it.
        if (job is null) return false;
        using var activity = TraceContexts.StartLinked($"job {job.Type}", [job.Traceparent]);
        activity?.SetTag("job.type", job.Type).SetTag("job.queue", queue).SetTag("job.attempt", job.Attempts);
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["JobId"] = job.Id, ["JobType"] = job.Type, ["CorrelationId"] = job.CorrelationId
        });
        var startedAt = clock.UtcNow;
        if (job.Attempts > job.MaxAttempts)
        {
            await RecordFailureAsync(job, startedAt,
                new TimeoutException("The job's lease expired during its last attempt."));
            return true;
        }
        try
        {
            await RunAsync(job, startedAt, handlersByType[job.Type], ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // Includes a handler's own timeout (TaskCanceledException without shutdown): retry with backoff.
            logger.LogWarning(exception, "Job {JobId} ({Type}) failed, attempt {Attempt}", job.Id, job.Type,
                job.Attempts);
            activity?.SetStatus(ActivityStatusCode.Error);
            await RecordFailureAsync(job, startedAt, exception);
        }
        return true;
    }

    private async Task<LeasedJob?> LeaseAsync(string[] types, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var now = clock.UtcNow;
        return await connection.QuerySingleOrDefaultAsync<LeasedJob>(new CommandDefinition("""
            UPDATE platform.jobs j
            SET status = 'RUNNING', locked_by = @workerId, locked_until = @lockedUntil, attempts = j.attempts + 1
            WHERE j.id = (
              SELECT id FROM platform.jobs
              WHERE queue = @queue AND type = ANY(@types)
                AND ((status = 'QUEUED' AND run_at <= @now) OR (status = 'RUNNING' AND locked_until < @now))
              ORDER BY run_at, id
              FOR UPDATE SKIP LOCKED
              LIMIT 1)
            RETURNING j.id, j.type, j.payload::text AS payload, j.attempts::int AS attempts,
                      j.max_attempts::int AS maxAttempts, j.correlation_id AS correlationId, j.traceparent
            """, new
        {
            workerId = WorkerId, queue, types, now, lockedUntil = now + LeaseDuration
        }, cancellationToken: ct));
    }

    private async Task RunAsync(LeasedJob job, DateTimeOffset startedAt, IJobHandler handler, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await handler.HandleAsync(new JobExecution(job.Id, job.Type, job.Payload, job.Attempts, job.CorrelationId,
            connection, transaction), ct);
        var isStillLeased = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE platform.jobs SET status = 'SUCCEEDED', locked_by = NULL, locked_until = NULL, last_error = NULL
            WHERE id = @Id AND status = 'RUNNING' AND locked_by = @workerId
            """, new { job.Id, workerId = WorkerId }, transaction, cancellationToken: ct)) == 1;
        if (!isStillLeased)
        {
            // Another worker reclaimed the expired lease and owns the job now: drop this run's writes.
            logger.LogWarning("Job {JobId} lost its lease; its writes are rolled back", job.Id);
            metrics.RecordRun(job.Type, JobRunOutcomes.LeaseLost);
            return;
        }
        await RecordAttemptAsync(connection, transaction, job, startedAt, "SUCCEEDED", error: null);
        await transaction.CommitAsync(ct);
        metrics.RecordRun(job.Type, JobRunOutcomes.Succeeded);
    }

    /// <summary>Retries later with backoff, or after the last attempt marks the job DEAD and dead-letters it.</summary>
    private async Task RecordFailureAsync(LeasedJob job, DateTimeOffset startedAt, Exception exception)
    {
        await using var connection = await dataSource.OpenConnectionAsync(CancellationToken.None);
        await using var transaction = await connection.BeginTransactionAsync(CancellationToken.None);
        var isLastAttempt = job.Attempts >= job.MaxAttempts;
        var error = StoredErrorOf(exception);
        var backoffSeconds = Math.Min(Math.Pow(2, job.Attempts) * BackoffBaseSeconds, MaxBackoffSeconds)
            + Random.Shared.Next(0, MaxJitterSeconds);
        // Both statements only touch a job this worker still leases; the dead letter is written only with DEAD.
        var deadLetters = await connection.ExecuteAsync(new CommandDefinition("""
            WITH failed AS (
              UPDATE platform.jobs
              SET status = CASE WHEN @isLastAttempt THEN 'DEAD' ELSE 'QUEUED' END,
                  run_at = CASE WHEN @isLastAttempt THEN run_at ELSE @retryAt END,
                  locked_by = NULL, locked_until = NULL, last_error = @error
              WHERE id = @Id AND status = 'RUNNING' AND locked_by = @workerId
              RETURNING id, payload, status)
            INSERT INTO platform.dead_letters (id, source, source_id, payload, error)
            SELECT @deadLetterId, 'JOB', id, payload, @error FROM failed WHERE status = 'DEAD'
            """, new
        {
            job.Id, workerId = WorkerId, isLastAttempt, retryAt = clock.UtcNow.AddSeconds(backoffSeconds),
            error, deadLetterId = ids.NewId()
        }, transaction));
        await RecordAttemptAsync(connection, transaction, job, startedAt, "FAILED", error);
        await transaction.CommitAsync(CancellationToken.None);
        // Counted once committed, so a failed commit can't count a dead letter that isn't there.
        metrics.RecordRun(job.Type, deadLetters == 1 ? JobRunOutcomes.Dead : JobRunOutcomes.Failed);
        if (deadLetters == 1) metrics.RecordDeadLetter();
    }

    /// <summary>
    /// What a failure leaves in the jobs, attempts and dead-letter tables: the message as a log record would carry it
    /// (ARC-09.1; security scan 2026-12-26), since a vendor's or Postgres's message can quote a phone number or a
    /// row's values, and these rows are kept for days. Cut to a length a table row can't be filled with.
    /// </summary>
    internal static string StoredErrorOf(Exception exception)
    {
        var text = LogRedactor.Redact(LogRedactor.MessageTextOf(exception));
        if (text.Length <= MaxStoredErrorLength) return text;
        // Never half of a character written as two (an emoji): Postgres refuses the lone half.
        var length = char.IsHighSurrogate(text[MaxStoredErrorLength - 1])
            ? MaxStoredErrorLength - 1
            : MaxStoredErrorLength;
        return text[..length];
    }

    private Task RecordAttemptAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, LeasedJob job,
        DateTimeOffset startedAt, string outcome, string? error) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO platform.job_attempts (id, job_id, attempt, started_at, finished_at, outcome, error)
            VALUES (@id, @jobId, @attempt, @startedAt, @finishedAt, @outcome, @error)
            """, new
        {
            id = ids.NewId(), jobId = job.Id, attempt = (short)job.Attempts, startedAt, finishedAt = clock.UtcNow,
            outcome, error
        }, transaction));

    private sealed record LeasedJob(Guid Id, string Type, string Payload, int Attempts, int MaxAttempts,
        Guid? CorrelationId, string? Traceparent);
}
