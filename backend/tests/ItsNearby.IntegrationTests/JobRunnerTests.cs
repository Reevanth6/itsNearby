using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ARC-04.6 job runner (ST-015). Each test uses its own job type, and a runner leases only the types it has
/// handlers for, so tests never see each other's jobs. ST-082 slice 2: what each run adds to
/// <c>job_runs_total</c> and <c>dead_letter_count</c>, read from the runner's own meters.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class JobRunnerTests(PostgresFixture database) : IDisposable
{
    private readonly TestClock _clock = new();
    private readonly MetricCapture _metrics = new();

    public void Dispose() => _metrics.Dispose();

    private double RunsOf(IJobHandler handler, string outcome) => _metrics.Sum(JobMetrics.JobRunsTotal,
        (JobMetrics.TypeTag, handler.JobType), (JobMetrics.OutcomeTag, outcome));

    [Fact]
    public async Task A_successful_job_commits_its_writes_with_SUCCEEDED_and_records_the_attempt()
    {
        var handler = new TestHandler(writeMarker: true);
        var jobId = await EnqueueAsync(handler.JobType);

        await DrainAsync(handler);

        var job = await ReadJobAsync(jobId);
        Assert.Equal(("SUCCEEDED", 1, null), (job.Status, job.Attempts, job.LockedBy));
        Assert.True(await HasMarkerAsync(jobId));
        Assert.Equal("SUCCEEDED", await ReadAttemptOutcomeAsync(jobId));
        Assert.Equal(1, RunsOf(handler, JobRunOutcomes.Succeeded));
        Assert.Equal(0, _metrics.Sum(JobMetrics.DeadLetterCount));
    }

    [Fact]
    public async Task A_failed_job_rolls_back_its_writes_and_is_retried_later_with_backoff()
    {
        // ARC-04.5: min(2^attempts × 5 s, 30 min) plus up to 5 s of jitter.
        var handler = new TestHandler(writeMarker: true, failWith: "provider down for +919845012345");
        var jobId = await EnqueueAsync(handler.JobType);

        await DrainAsync(handler);

        var job = await ReadJobAsync(jobId);
        Assert.Equal(("QUEUED", 1, "provider down for +91XXXXXX2345"), (job.Status, job.Attempts, job.LastError));
        var delay = new DateTimeOffset(job.RunAtUtc, TimeSpan.Zero) - _clock.UtcNow;
        Assert.InRange(delay, TimeSpan.FromSeconds(9.99), TimeSpan.FromSeconds(10 + JobRunner.MaxJitterSeconds));
        Assert.False(await HasMarkerAsync(jobId));
        Assert.Equal("FAILED", await ReadAttemptOutcomeAsync(jobId));
        Assert.Equal((1, 0, 0), (RunsOf(handler, JobRunOutcomes.Failed), RunsOf(handler, JobRunOutcomes.Dead),
            _metrics.Sum(JobMetrics.DeadLetterCount)));
    }

    [Fact]
    public async Task A_job_that_fails_its_last_attempt_is_dead_and_dead_lettered()
    {
        var handler = new TestHandler(failWith: "still broken");
        var jobId = await EnqueueAsync(handler.JobType);
        await ExecuteAsync("UPDATE platform.jobs SET max_attempts = 1 WHERE id = @jobId", new { jobId });

        await DrainAsync(handler);

        Assert.Equal("DEAD", (await ReadJobAsync(jobId)).Status);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("still broken", await connection.ExecuteScalarAsync<string>(
            "SELECT error FROM platform.dead_letters WHERE source = 'JOB' AND source_id = @jobId", new { jobId }));
        Assert.Equal((1, 0, 1), (RunsOf(handler, JobRunOutcomes.Dead), RunsOf(handler, JobRunOutcomes.Failed),
            _metrics.Sum(JobMetrics.DeadLetterCount)));
    }

    [Fact]
    public async Task A_worker_leaves_job_types_it_has_no_handler_for()
    {
        // Rolling deploy: an older worker must not lease (and burn the attempts of) a type only newer workers know.
        var jobId = await EnqueueAsync($"test.unknown.{Guid.NewGuid():N}");

        await DrainAsync(new TestHandler());

        Assert.Equal(("QUEUED", 0), Summary(await ReadJobAsync(jobId)));
    }

    [Fact]
    public async Task A_job_reclaimed_after_its_last_attempt_is_dead_and_not_run_again()
    {
        // A job that crashed its worker (or outran the lease) on its last attempt must not be reclaimed forever.
        var handler = new TestHandler();
        var jobId = await EnqueueAsync(handler.JobType);
        await ExecuteAsync("""
            UPDATE platform.jobs SET status = 'RUNNING', attempts = 1, max_attempts = 1,
                   locked_by = 'crashed-worker', locked_until = @expired
            WHERE id = @jobId
            """, new { jobId, expired = _clock.UtcNow.AddSeconds(-1) });

        await DrainAsync(handler);

        Assert.Equal("DEAD", (await ReadJobAsync(jobId)).Status);
        Assert.Equal(0, handler.CallCount);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Contains("lease expired", await connection.ExecuteScalarAsync<string>(
            "SELECT error FROM platform.dead_letters WHERE source = 'JOB' AND source_id = @jobId", new { jobId }));
    }

    [Fact]
    public async Task A_job_is_not_run_before_its_time()
    {
        var handler = new TestHandler();
        var jobId = await EnqueueAsync(handler.JobType, runAt: _clock.UtcNow.AddHours(1));

        await DrainAsync(handler);

        Assert.Equal(("QUEUED", 0), Summary(await ReadJobAsync(jobId)));
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task An_expired_lease_is_reclaimed_by_another_worker()
    {
        // ARC-04.6: a worker that crashed mid-job leaves a RUNNING job; once its lease expires it runs again.
        var handler = new TestHandler();
        var jobId = await EnqueueAsync(handler.JobType);
        await ExecuteAsync("""
            UPDATE platform.jobs SET status = 'RUNNING', locked_by = 'crashed-worker', locked_until = @expired
            WHERE id = @jobId
            """, new { jobId, expired = _clock.UtcNow.AddSeconds(-1) });

        await DrainAsync(handler);

        Assert.Equal("SUCCEEDED", (await ReadJobAsync(jobId)).Status);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task A_run_that_lost_its_lease_rolls_its_writes_back()
    {
        // Fencing: another worker reclaimed the job while this run was still busy; only one run may commit.
        var jobId = Guid.Empty;
        var handler = new TestHandler(writeMarker: true, onHandle: () => ExecuteAsync(
            "UPDATE platform.jobs SET locked_by = 'other-worker' WHERE id = @jobId", new { jobId }));
        jobId = await EnqueueAsync(handler.JobType);

        await DrainAsync(handler);

        var job = await ReadJobAsync(jobId);
        Assert.Equal(("RUNNING", "other-worker"), (job.Status, job.LockedBy));
        Assert.False(await HasMarkerAsync(jobId));
        Assert.Equal((1, 0), (RunsOf(handler, JobRunOutcomes.LeaseLost), RunsOf(handler, JobRunOutcomes.Succeeded)));
    }

    [Fact]
    public void Each_scheduled_type_and_the_dead_letters_count_from_zero_when_the_worker_starts()
    {
        // A missed-job rule needs a success series to exist before the first success (design §11).
        new JobMetrics(_metrics.Factory, [new RecurringJob("test.scheduled", TimeSpan.FromHours(1))]).RecordZeros();

        Assert.Equal([0d], _metrics.All(JobMetrics.DeadLetterCount).Select(measurement => measurement.Value));
        var start = Assert.Single(_metrics.All(JobMetrics.JobRunsTotal));
        Assert.Equal(0, start.Value);
        Assert.True(start.HasTags((JobMetrics.TypeTag, "test.scheduled"),
            (JobMetrics.OutcomeTag, JobRunOutcomes.Succeeded), (JobMetrics.PeriodTag, "1h")));
    }

    [Theory]
    [InlineData(10, "10m")]
    [InlineData(60, "1h")]
    [InlineData(1440, "1d")]
    public void A_schedules_period_is_the_label_its_stuck_job_rule_reads(int minutes, string period) =>
        Assert.Equal(period, JobMetrics.PeriodOf(TimeSpan.FromMinutes(minutes)));

    [Theory]
    [InlineData(30)]
    [InlineData(360)]
    [InlineData(2880)]
    public void A_schedule_with_a_period_no_rule_reads_stops_the_worker(int minutes) =>
        Assert.Throws<InvalidOperationException>(() => JobMetrics.PeriodOf(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public async Task A_shutdown_during_a_job_keeps_its_lease_for_another_worker()
    {
        using var stopping = new CancellationTokenSource();
        var handler = new TestHandler(onHandle: async () =>
        {
            await stopping.CancelAsync();
            stopping.Token.ThrowIfCancellationRequested();
        });
        var jobId = await EnqueueAsync(handler.JobType);
        var runner = CreateRunner(handler);

        var hasRun = await runner.RunSafelyAsync(Handlers(handler), stopping.Token);

        Assert.False(hasRun);
        var job = await ReadJobAsync(jobId);
        Assert.Equal(("RUNNING", runner.WorkerId), (job.Status, job.LockedBy));
    }

    [Fact]
    public async Task Background_service_runs_due_jobs_until_stopped()
    {
        var handler = new TestHandler();
        var jobId = await EnqueueAsync(handler.JobType);
        var runner = CreateRunner(handler);

        await runner.StartAsync(CancellationToken.None);
        var status = await WaitForStatusAsync(jobId, "SUCCEEDED", TimeSpan.FromSeconds(20));
        await runner.StopAsync(CancellationToken.None);

        Assert.Equal("SUCCEEDED", status);
        Assert.True(runner.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Background_service_keeps_running_after_failing_runs()
    {
        // A database outage must not crash the worker; the next run retries.
        await using var unreachable = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");
        var logger = new ErrorCountingLogger(errorsToWaitFor: 2);
        var runner = new JobRunner(Jobs.DefaultQueue, unreachable, [], _clock, new UuidV7Generator(),
            new JobMetrics(TestMeters.Factory, []), logger);

        await runner.StartAsync(CancellationToken.None);
        await logger.WaitAsync(TimeSpan.FromSeconds(30));
        var isRunningAfterFailures = runner.ExecuteTask is { IsCompleted: false };
        await runner.StopAsync(CancellationToken.None);

        Assert.True(isRunningAfterFailures);
        Assert.True(runner.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task The_scheduler_keeps_one_active_job_per_dedup_key()
    {
        var type = $"test.dedup.{Guid.NewGuid():N}";

        await EnqueueAsync(type, dedupKey: type);
        await EnqueueAsync(type, dedupKey: type);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM platform.jobs WHERE type = @type", new { type }));
    }

    [Fact]
    public async Task A_runner_leases_only_jobs_on_its_own_queue()
    {
        // ARC-04.7: each queue has its own runners.
        var handler = new TestHandler();
        var jobId = await EnqueueAsync(handler.JobType, queue: "test-other");

        await DrainAsync(handler);
        var statusLeftByDefaultRunner = (await ReadJobAsync(jobId)).Status;
        var otherRunner = CreateRunner("test-other", handler);
        while (await otherRunner.RunNextAsync(Handlers(handler), CancellationToken.None)) { }

        Assert.Equal(("QUEUED", "SUCCEEDED"), (statusLeftByDefaultRunner, (await ReadJobAsync(jobId)).Status));
    }

    [Fact]
    public async Task A_job_locked_by_another_runner_mid_lease_is_skipped_not_waited_for()
    {
        // ARC-04.6, CS-46/48: the lease takes the row with FOR UPDATE SKIP LOCKED, so two runners never lease one
        // job. Another connection holds the first job's row lock, as a runner part-way through leasing it would.
        var handler = new TestHandler();
        var lockedJobId = await EnqueueAsync(handler.JobType, runAt: _clock.UtcNow.AddSeconds(-2));
        var freeJobId = await EnqueueAsync(handler.JobType, runAt: _clock.UtcNow.AddSeconds(-1));
        await using var otherRunner = await database.DataSource.OpenConnectionAsync();
        await using var otherLease = await otherRunner.BeginTransactionAsync();
        await otherRunner.ExecuteAsync("SELECT id FROM platform.jobs WHERE id = @lockedJobId FOR UPDATE",
            new { lockedJobId }, otherLease);

        var runner = CreateRunner(handler);
        // Bounded: without SKIP LOCKED the lease would wait on the lock instead.
        var hasRun = await runner.RunNextAsync(Handlers(handler), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(20));
        var hasRunAgain = await runner.RunNextAsync(Handlers(handler), CancellationToken.None);
        await otherLease.RollbackAsync();

        Assert.Equal((true, false), (hasRun, hasRunAgain));
        Assert.Equal(("QUEUED", 0), Summary(await ReadJobAsync(lockedJobId)));
        Assert.Equal(("SUCCEEDED", 1), Summary(await ReadJobAsync(freeJobId)));
    }

    [Fact]
    public async Task A_job_leased_by_one_runner_is_not_leased_by_another()
    {
        // ARC-04.7 concurrency, CS-48: the first runner holds its job at a gate while the second leases.
        using var firstJobHeld = new SemaphoreSlim(0);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var handler = new TestHandler(onHandle: async () =>
        {
            if (Interlocked.Increment(ref calls) != 1) return;
            firstJobHeld.Release();
            await release.Task;
        });
        var firstJobId = await EnqueueAsync(handler.JobType, runAt: _clock.UtcNow.AddSeconds(-2));
        var secondJobId = await EnqueueAsync(handler.JobType, runAt: _clock.UtcNow.AddSeconds(-1));

        var firstRun = CreateRunner(handler).RunNextAsync(Handlers(handler), CancellationToken.None);
        bool hasSecondRun, hasThirdRun;
        try
        {
            Assert.True(await firstJobHeld.WaitAsync(TimeSpan.FromSeconds(20)));
            var secondRunner = CreateRunner(handler);
            hasSecondRun = await secondRunner.RunNextAsync(Handlers(handler), CancellationToken.None);
            hasThirdRun = await secondRunner.RunNextAsync(Handlers(handler), CancellationToken.None);
        }
        finally
        {
            release.TrySetResult();
            await firstRun;
        }

        Assert.Equal((true, false, 2), (hasSecondRun, hasThirdRun, calls));
        Assert.Equal(("SUCCEEDED", 1), Summary(await ReadJobAsync(firstJobId)));
        Assert.Equal(("SUCCEEDED", 1), Summary(await ReadJobAsync(secondJobId)));
    }

    private JobRunner CreateRunner(params IJobHandler[] handlers) => CreateRunner(Jobs.DefaultQueue, handlers);

    private JobRunner CreateRunner(string queue, params IJobHandler[] handlers) =>
        new(queue, database.DataSource, handlers, _clock, new UuidV7Generator(), new JobMetrics(_metrics.Factory, []),
            NullLogger<JobRunner>.Instance);

    private static Dictionary<string, IJobHandler> Handlers(params IJobHandler[] handlers) =>
        handlers.ToDictionary(handler => handler.JobType);

    /// <summary>Runs due jobs until none is left. Failed jobs move into the future, so this always ends.</summary>
    private async Task DrainAsync(params IJobHandler[] handlers)
    {
        var runner = CreateRunner(handlers);
        while (await runner.RunNextAsync(Handlers(handlers), CancellationToken.None)) { }
    }

    private async Task<Guid> EnqueueAsync(string type, DateTimeOffset? runAt = null, string? dedupKey = null,
        string queue = Jobs.DefaultQueue)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new JobScheduler(new UuidV7Generator(), _clock).EnqueueAsync(connection, transaction,
            new NewJob(type, new { note = "test" }, runAt, dedupKey, Queue: queue), CancellationToken.None);
        await transaction.CommitAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM platform.jobs WHERE type = @type ORDER BY created_at DESC LIMIT 1", new { type });
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<JobRow> ReadJobAsync(Guid jobId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<JobRow>("""
            SELECT status, attempts::int AS attempts, locked_by AS lockedBy, last_error AS lastError,
                   run_at AS runAtUtc
            FROM platform.jobs WHERE id = @jobId
            """, new { jobId });
    }

    private async Task<string?> WaitForStatusAsync(Guid jobId, string status, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        string current;
        while ((current = (await ReadJobAsync(jobId)).Status) != status && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        return current;
    }

    /// <summary>The handler's own write: an inbox row keyed by the job id, in the job's transaction.</summary>
    private async Task<bool> HasMarkerAsync(Guid jobId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM platform.inbox_consumptions WHERE event_id = @jobId)", new { jobId });
    }

    private async Task<string?> ReadAttemptOutcomeAsync(Guid jobId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string?>(
            "SELECT outcome FROM platform.job_attempts WHERE job_id = @jobId", new { jobId });
    }

    private static (string Status, int Attempts) Summary(JobRow job) => (job.Status, job.Attempts);

    private sealed record JobRow(string Status, int Attempts, string? LockedBy, string? LastError, DateTime RunAtUtc);

    private sealed class TestHandler(bool writeMarker = false, string? failWith = null, Func<Task>? onHandle = null)
        : IJobHandler
    {
        // Letters only: a metric label refuses a run of digits (MetricTags, S-19), which a uuid's text has.
        public string JobType { get; } = "test." + string.Concat(Guid.NewGuid().ToString("N")
            .Select(digit => (char)('a' + Convert.ToInt32(digit.ToString(), 16))));

        public int CallCount { get; private set; }

        public async Task HandleAsync(JobExecution job, CancellationToken ct)
        {
            CallCount++;
            if (writeMarker)
                await job.Connection.ExecuteAsync(
                    "INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES ('job-runner-test', @Id)",
                    new { job.Id }, job.Transaction);
            if (onHandle is not null) await onHandle();
            if (failWith is not null) throw new InvalidOperationException(failWith);
        }
    }

    private sealed class ErrorCountingLogger(int errorsToWaitFor) : ILogger<JobRunner>
    {
        private readonly TaskCompletionSource _enoughErrors = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _errorCount;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && Interlocked.Increment(ref _errorCount) >= errorsToWaitFor)
                _enoughErrors.TrySetResult();
        }

        public Task WaitAsync(TimeSpan timeout) => _enoughErrors.Task.WaitAsync(timeout);
    }
}
