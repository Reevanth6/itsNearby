using System.Globalization;
using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>
/// A background job as its handler receives it (ARC-04.6). The handler writes through <see cref="Connection"/> and
/// <see cref="Transaction"/>; the job runner commits them together with the job's SUCCEEDED status, so database work
/// happens exactly once. Work outside the database must be idempotent: a failed attempt is retried.
/// </summary>
public sealed record JobExecution(Guid Id, string Type, string Payload, int Attempt, Guid? CorrelationId,
    NpgsqlConnection Connection, NpgsqlTransaction Transaction)
{
    /// <summary>The payload as the scheduler serialised it. Never null: the scheduler only stores objects.</summary>
    public T PayloadAs<T>() => JsonSerializer.Deserialize<T>(Payload, Jobs.PayloadJson)!;
}

/// <summary>Runs one type of job (ARC-04.6). Handlers are registered in the worker.</summary>
public interface IJobHandler
{
    string JobType { get; }

    Task HandleAsync(JobExecution job, CancellationToken ct);
}

/// <summary>
/// A job to enqueue. RunAt defaults to now. A DedupKey keeps at most one active (queued or running) job per key
/// (ux_jobs_dedup_active). The queue (ARC-04.7) must be one the worker runs (Jobs:Queues), or nothing leases the job:
/// event deliveries are checked at worker start, other jobs use the default queue. The Traceparent the worker's span
/// links to is the current span's unless given (an event delivery carries its event's, ST-082; an event stored
/// without one, written before migration 0052 or with telemetry off, links to the dispatch span instead).
/// </summary>
public sealed record NewJob(string Type, object Payload, DateTimeOffset? RunAt = null, string? DedupKey = null,
    Guid? CorrelationId = null, string Queue = Jobs.DefaultQueue, string? Traceparent = null);

public static class Jobs
{
    /// <summary>ARC-04.7 queue for small jobs.</summary>
    public const string DefaultQueue = "default";

    internal static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Enqueues jobs inside the caller's transaction, so a job exists only if the change that needs it committed
/// (ARC-04.1, ARC-04.6).
/// </summary>
public sealed class JobScheduler(IIdGenerator ids, IClock clock)
{
    public Task EnqueueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, NewJob job,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO platform.jobs (id, queue, type, payload, run_at, dedup_key, correlation_id, traceparent)
            VALUES (@id, @queue, @Type, @payload::jsonb, @runAt, @DedupKey, @CorrelationId, @traceparent)
            ON CONFLICT (dedup_key) WHERE dedup_key IS NOT NULL AND status IN ('QUEUED','RUNNING') DO NOTHING
            """, new
        {
            id = ids.NewId(), queue = job.Queue, job.Type,
            payload = JsonSerializer.Serialize(job.Payload, Jobs.PayloadJson),
            runAt = job.RunAt ?? clock.UtcNow, job.DedupKey, job.CorrelationId,
            traceparent = job.Traceparent ?? TraceContexts.Current()
        }, transaction, cancellationToken: ct));

    /// <summary>
    /// ARC-04.8 scheduled work: enqueues a recurring job for one window, at most once per type and window, even after
    /// the window's job has finished (the dedup key is checked in every status).
    /// </summary>
    public Task EnqueueForWindowAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, RecurringJob job,
        DateTimeOffset windowStart, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO platform.jobs (id, queue, type, payload, run_at, dedup_key)
            SELECT @id, @queue, @Type, @payload::jsonb, @windowStart, @dedupKey
            WHERE NOT EXISTS (SELECT 1 FROM platform.jobs WHERE dedup_key = @dedupKey)
            ON CONFLICT (dedup_key) WHERE dedup_key IS NOT NULL AND status IN ('QUEUED','RUNNING') DO NOTHING
            """, new
        {
            id = ids.NewId(), queue = Jobs.DefaultQueue, job.Type, windowStart,
            payload = JsonSerializer.Serialize(new { windowStart }, Jobs.PayloadJson),
            dedupKey = job.GetDedupKey(windowStart)
        }, transaction, cancellationToken: ct));
}

/// <summary>
/// A job that runs once every <see cref="Interval"/> (ARC-04.8). Windows are aligned to UTC multiples of the interval,
/// so every worker replica agrees on them.
/// </summary>
public sealed record RecurringJob(string Type, TimeSpan Interval)
{
    public DateTimeOffset GetWindowStart(DateTimeOffset now) =>
        new(now.UtcTicks - now.UtcTicks % Interval.Ticks, TimeSpan.Zero);

    /// <summary>
    /// The key that makes a window run once. Culture-invariant: replicas with different locales (another time
    /// separator or calendar) must build the same key.
    /// </summary>
    public string GetDedupKey(DateTimeOffset windowStart) =>
        string.Create(CultureInfo.InvariantCulture, $"{Type}:{windowStart.UtcDateTime:yyyy-MM-ddTHH:mm}Z");

    /// <summary>
    /// Checked at worker startup. Every schedule needs a handler (otherwise its jobs queue up forever), a whole number
    /// of minutes of at least one (the dedup key has minute resolution), and an interval no longer than the shortest
    /// job retention (otherwise a purged window's job could be created again).
    /// </summary>
    public static void EnsureValid(IEnumerable<RecurringJob> schedules, IReadOnlySet<string> handledTypes,
        TimeSpan shortestJobRetention)
    {
        foreach (var schedule in schedules)
        {
            if (!handledTypes.Contains(schedule.Type))
                throw new InvalidOperationException($"Recurring job '{schedule.Type}' has no job handler.");
            if (schedule.Interval < TimeSpan.FromMinutes(1) || schedule.Interval.Ticks % TimeSpan.TicksPerMinute != 0)
                throw new InvalidOperationException(
                    $"Recurring job '{schedule.Type}' needs a whole number of minutes, at least one.");
            if (schedule.Interval > shortestJobRetention)
                throw new InvalidOperationException(
                    $"Recurring job '{schedule.Type}' runs less often than finished jobs are kept.");
        }
    }
}
