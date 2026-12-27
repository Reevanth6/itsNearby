using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-017 retention purges (ARC-04.8, 05 §4) and the recurring-job scheduler. Rows are seeded on both sides of each
/// cut-off; only this test's rows are asserted on.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RetentionTests(PostgresFixture database)
{
    private readonly TestClock _clock = new();

    [Fact]
    public async Task Sign_in_codes_older_than_24_hours_go_and_newer_ones_stay()
    {
        // 05 §4: OTP challenges 24 h then purge. The send limits look back 24 h at most, so nothing they count goes.
        var oldCode = await SeedChallengeAsync(TimeSpan.FromHours(25));
        var recentCode = await SeedChallengeAsync(TimeSpan.FromHours(23));

        await RunIdentityPurgeAsync();

        Assert.False(await ExistsAsync("identity.otp_challenges", oldCode));
        Assert.True(await ExistsAsync("identity.otp_challenges", recentCode));
    }

    [Fact]
    public async Task Expired_step_up_grants_go_first_so_their_codes_and_sessions_can_go_too()
    {
        // Foreign-key order: a grant points at its code and its session.
        var user = await SeedUserAsync();
        var oldSession = await SeedSessionAsync(user, refreshExpiredAgo: TimeSpan.FromDays(31));
        var oldCode = await SeedChallengeAsync(TimeSpan.FromHours(25));
        var expiredGrant = await SeedGrantAsync(oldSession, oldCode, expiresIn: TimeSpan.FromMinutes(-1));
        var liveSession = await SeedSessionAsync(user, refreshExpiredAgo: TimeSpan.FromDays(-10));
        var liveGrant = await SeedGrantAsync(liveSession, await SeedChallengeAsync(TimeSpan.FromMinutes(2)),
            expiresIn: TimeSpan.FromMinutes(3));

        await RunIdentityPurgeAsync();

        Assert.False(await ExistsAsync("identity.step_up_grants", expiredGrant));
        Assert.False(await ExistsAsync("identity.otp_challenges", oldCode));
        Assert.False(await ExistsAsync("identity.sessions", oldSession));
        Assert.True(await ExistsAsync("identity.step_up_grants", liveGrant));
        Assert.True(await ExistsAsync("identity.sessions", liveSession));
    }

    [Fact]
    public async Task Staff_look_ups_of_people_go_after_a_day()
    {
        // ST-081 design §3: they count the hour's limit; the audit row is the record.
        var staff = await SeedUserAsync();
        var gone = await SeedLookupAsync(staff, TimeSpan.FromHours(25));
        var kept = await SeedLookupAsync(staff, TimeSpan.FromHours(23));

        await RunIdentityPurgeAsync();

        Assert.False(await ExistsAsync("identity.staff_user_lookups", gone));
        Assert.True(await ExistsAsync("identity.staff_user_lookups", kept));
    }

    [Fact]
    public async Task Sessions_go_30_days_after_their_refresh_expiry()
    {
        // 05 §4: sessions/refresh tokens expiry + 30 d.
        var user = await SeedUserAsync();
        var gone = await SeedSessionAsync(user, refreshExpiredAgo: TimeSpan.FromDays(31));
        var kept = await SeedSessionAsync(user, refreshExpiredAgo: TimeSpan.FromDays(29));

        await RunIdentityPurgeAsync();

        Assert.False(await ExistsAsync("identity.sessions", gone));
        Assert.True(await ExistsAsync("identity.sessions", kept));
    }

    [Fact]
    public async Task Purging_a_long_sessions_first_row_does_not_move_its_90_day_limit()
    {
        // BUG-014, ID-X1: each refresh adds a row, and the limit was counted from the oldest one left.
        await using var host = new AuthTestHost(database, new TestHostOverrides(Clock: _clock));
        var session = await host.SignInAsync(AuthTestHost.NewPhone());
        var userId = session.GetProperty("user").GetProperty("id").GetGuid();
        for (var refresh = 0; refresh < 3; refresh++)
        {
            _clock.Advance(TimeSpan.FromDays(29));
            await RunIdentityPurgeAsync();
            var refreshed = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(session));
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
            session = await AuthTestHost.ReadJsonAsync(refreshed);
        }
        var rowsLeft = await CountAsync("SELECT count(*) FROM identity.sessions WHERE user_id = @id", userId);
        _clock.Advance(TimeSpan.FromDays(3)); // day 90

        var atTheLimit = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(session));

        Assert.Equal(3, rowsLeft); // of 4: the purge took the sign-in's row
        Assert.Equal(HttpStatusCode.Unauthorized, atTheLimit.StatusCode);
    }

    [Fact]
    public async Task Export_files_past_their_window_go_even_if_their_own_cleanup_never_ran()
    {
        // Security review ST-015 S-1: a safety net for a DataExportCleanup job that went DEAD.
        var user = await SeedUserAsync();
        var expired = await SeedExportAsync(user, expiresIn: TimeSpan.FromMinutes(-1));
        var live = await SeedExportAsync(user, expiresIn: TimeSpan.FromDays(3));

        await RunIdentityPurgeAsync();

        Assert.False(await ExistsAsync("identity.data_exports", expired, idColumn: "request_id"));
        Assert.True(await ExistsAsync("identity.data_exports", live, idColumn: "request_id"));
    }

    [Fact]
    public async Task Expired_idempotency_keys_go()
    {
        // API-03.2: an answer is replayable for 24 h, then the key may be reused.
        var expiredKey = await SeedIdempotencyKeyAsync(expiresIn: TimeSpan.FromSeconds(-1));
        var liveKey = await SeedIdempotencyKeyAsync(expiresIn: TimeSpan.FromHours(1));

        await RunPlatformPurgeAsync();

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var remaining = (await connection.QueryAsync<string>(
            "SELECT key FROM platform.idempotency_keys WHERE key = ANY(@keys)",
            new { keys = new[] { expiredKey, liveKey } })).ToList();
        Assert.Equal([liveKey], remaining);
    }

    [Fact]
    public async Task Finished_jobs_go_after_7_days_and_dead_ones_after_30_with_their_attempts()
    {
        var oldSucceeded = await SeedJobAsync("SUCCEEDED", TimeSpan.FromDays(8), withAttempt: true);
        var recentSucceeded = await SeedJobAsync("SUCCEEDED", TimeSpan.FromDays(6));
        var oldDeadReplayed = await SeedJobAsync("DEAD", TimeSpan.FromDays(31));
        await SeedDeadLetterAsync(oldDeadReplayed, replayed: true);
        var recentDead = await SeedJobAsync("DEAD", TimeSpan.FromDays(10)); // still replayable (ARC-04.9)
        var oldQueued = await SeedJobAsync("QUEUED", TimeSpan.FromDays(40)); // waiting work is never purged

        await RunPlatformPurgeAsync();

        Assert.False(await ExistsAsync("platform.jobs", oldSucceeded));
        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM platform.job_attempts WHERE job_id = @id", oldSucceeded));
        Assert.False(await ExistsAsync("platform.jobs", oldDeadReplayed));
        Assert.True(await ExistsAsync("platform.jobs", recentSucceeded));
        Assert.True(await ExistsAsync("platform.jobs", recentDead));
        Assert.True(await ExistsAsync("platform.jobs", oldQueued));
    }

    [Fact]
    public async Task A_dead_job_nobody_has_replayed_is_kept_whatever_its_age()
    {
        // ARC-04.9: a failure nobody dealt with (e.g. a DPDP deletion job) must stay replayable.
        var unreplayed = await SeedJobAsync("DEAD", TimeSpan.FromDays(90));
        await SeedDeadLetterAsync(unreplayed, replayed: false);

        await RunPlatformPurgeAsync();

        Assert.True(await ExistsAsync("platform.jobs", unreplayed));
    }

    [Fact]
    public async Task A_dead_job_without_any_dead_letter_goes_after_30_days()
    {
        // Nothing left to replay, so nothing to keep (e.g. once dead letters themselves get a retention rule).
        var dead = await SeedJobAsync("DEAD", TimeSpan.FromDays(31));

        await RunPlatformPurgeAsync();

        Assert.False(await ExistsAsync("platform.jobs", dead));
    }

    [Fact]
    public void The_worker_refuses_to_start_with_a_schedule_no_handler_runs()
    {
        // ARC-04.8: such a schedule would queue one job per window that nothing ever runs or purges.
        var orphan = new RecurringJob($"test.orphan.{Guid.NewGuid():N}", TimeSpan.FromHours(1));

        var error = Assert.Throws<InvalidOperationException>(() => new RecurringJobScheduler(database.DataSource,
            [orphan], handlers: [], new PlatformRetentionOptions(), new JobScheduler(new UuidV7Generator(), _clock),
            _clock, NullLogger<RecurringJobScheduler>.Instance));

        Assert.Contains("has no job handler", error.Message);
    }

    [Fact]
    public async Task Every_registered_schedule_has_a_handler_when_the_scheduler_is_built()
    {
        // ARC-04.8 composition: Identity's and the platform's job registrations, as the worker uses them.
        var services = new ServiceCollection();
        services.AddSingleton(database.DataSource).AddSingleton<IClock>(_clock).AddSingleton<OutboxWriter>()
            .AddSingleton<IIdGenerator, UuidV7Generator>().AddSingleton<JobScheduler>().AddLogging()
            .AddSingleton<ItsNearby.Modules.Admin.Contracts.IAuditLog, ItsNearby.Modules.Admin.AuditLog>();
        IdentityModule.RegisterJobs(services, WorkerSettings.WithFieldKey);
        IdentityModule.RegisterPersonalData(services);
        PlatformJobs.Register(services, new ConfigurationBuilder().Build());
        services.AddSingleton<RecurringJobScheduler>();
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<RecurringJobScheduler>(); // throws if a schedule has no handler

        Assert.Equivalent(new[] { IdentityRetentionCleanup.Schedule, PlatformRetentionCleanup.Schedule },
            provider.GetServices<RecurringJob>());
    }

    [Fact]
    public async Task A_recurring_job_is_enqueued_once_per_window_even_after_it_finished()
    {
        // ARC-04.8: single run per type and window, across worker replicas and repeated checks.
        var schedule = new RecurringJob($"test.recurring.{Guid.NewGuid():N}", TimeSpan.FromHours(1));
        var scheduler = CreateScheduler(schedule);

        await scheduler.ScheduleDueAsync(CancellationToken.None);
        await scheduler.ScheduleDueAsync(CancellationToken.None); // a second replica's check
        await ExecuteAsync("UPDATE platform.jobs SET status = 'SUCCEEDED' WHERE type = @Type", new { schedule.Type });
        await scheduler.ScheduleDueAsync(CancellationToken.None); // after the window's job finished
        var withinTheWindow = await CountJobsAsync(schedule.Type);
        _clock.Advance(TimeSpan.FromHours(1));
        await scheduler.ScheduleDueAsync(CancellationToken.None);

        Assert.Equal(1, withinTheWindow);
        Assert.Equal(2, await CountJobsAsync(schedule.Type));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var runAt = await connection.QueryFirstAsync<DateTime>(
            "SELECT run_at FROM platform.jobs WHERE type = @Type ORDER BY run_at DESC", new { schedule.Type });
        Assert.Equal(schedule.GetWindowStart(_clock.UtcNow), new DateTimeOffset(runAt, TimeSpan.Zero));
    }

    [Fact]
    public async Task Background_scheduler_checks_repeatedly_and_still_creates_one_job_per_window()
    {
        var schedule = new RecurringJob($"test.recurring.{Guid.NewGuid():N}", TimeSpan.FromHours(1));
        var scheduler = NewScheduler(database.DataSource, [schedule], NullLogger<RecurringJobScheduler>.Instance,
            checkInterval: TimeSpan.FromMilliseconds(50));

        await scheduler.StartAsync(CancellationToken.None);
        var created = await WaitUntilAsync(async () => await CountJobsAsync(schedule.Type) > 0,
            TimeSpan.FromSeconds(20));
        await Task.Delay(TimeSpan.FromMilliseconds(500)); // several more checks in the same window
        await scheduler.StopAsync(CancellationToken.None);

        Assert.True(created);
        Assert.Equal(1, await CountJobsAsync(schedule.Type));
        Assert.True(scheduler.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_cancelled_check_is_not_an_error()
    {
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();
        var logger = new ErrorCountingLogger(errorsToWaitFor: 1);
        var scheduler = NewScheduler(database.DataSource, [PlatformRetentionCleanup.Schedule], logger);

        await scheduler.ScheduleSafelyAsync(stopping.Token);

        Assert.Equal(0, logger.ErrorCount);
    }

    [Fact]
    public async Task Background_scheduler_keeps_running_after_failing_checks()
    {
        // A database outage must not stop the worker; the next check retries.
        await using var unreachable = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");
        var logger = new ErrorCountingLogger(errorsToWaitFor: 1);
        var scheduler = NewScheduler(unreachable, [PlatformRetentionCleanup.Schedule], logger);

        await scheduler.StartAsync(CancellationToken.None);
        await logger.WaitAsync(TimeSpan.FromSeconds(30));
        var isRunningAfterFailure = scheduler.ExecuteTask is { IsCompleted: false };
        await scheduler.StopAsync(CancellationToken.None);

        Assert.True(isRunningAfterFailure);
        Assert.True(scheduler.ExecuteTask!.IsCompletedSuccessfully);
    }

    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition()) return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
        return false;
    }

    private RecurringJobScheduler CreateScheduler(params RecurringJob[] schedules) =>
        NewScheduler(database.DataSource, schedules, NullLogger<RecurringJobScheduler>.Instance);

    /// <summary>A scheduler whose schedules each have a handler, as the worker's startup check requires.</summary>
    private RecurringJobScheduler NewScheduler(NpgsqlDataSource dataSource, RecurringJob[] schedules,
        ILogger<RecurringJobScheduler> logger, TimeSpan? checkInterval = null) =>
        new(dataSource, schedules, schedules.Select(schedule => new NamedHandler(schedule.Type)),
            new PlatformRetentionOptions(), new JobScheduler(new UuidV7Generator(), _clock), _clock, logger)
        {
            CheckInterval = checkInterval ?? TimeSpan.FromSeconds(30)
        };

    private sealed class NamedHandler(string jobType) : IJobHandler
    {
        public string JobType => jobType;

        public Task HandleAsync(JobExecution job, CancellationToken ct) => Task.CompletedTask;
    }

    private async Task SeedDeadLetterAsync(Guid jobId, bool replayed)
    {
        await ExecuteAsync("""
            INSERT INTO platform.dead_letters (id, source, source_id, payload, error, replayed_at)
            VALUES (@id, 'JOB', @jobId, '{}'::jsonb, 'failed', @replayedAt)
            """, new
        {
            id = Guid.CreateVersion7(), jobId, replayedAt = replayed ? _clock.UtcNow : (DateTimeOffset?)null
        });
    }

    private Task RunIdentityPurgeAsync() =>
        RunAsync(new IdentityRetentionCleanup(_clock, new IdentityRetentionOptions()));

    private Task RunPlatformPurgeAsync() =>
        RunAsync(new PlatformRetentionCleanup(_clock, new PlatformRetentionOptions()));

    /// <summary>Runs a handler the way the job runner does: in one transaction that then commits.</summary>
    private async Task RunAsync(IJobHandler handler)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await handler.HandleAsync(new JobExecution(Guid.CreateVersion7(), handler.JobType,
            JsonSerializer.Serialize(new { windowStart = _clock.UtcNow }), 1, null, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<Guid> SeedUserAsync()
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync("INSERT INTO identity.users (id, phone_e164) VALUES (@id, @phone)",
            new { id, phone = AuthTestHost.NewPhone() });
        return id;
    }

    private async Task<Guid> SeedChallengeAsync(TimeSpan age)
    {
        var id = Guid.CreateVersion7();
        var createdAt = _clock.UtcNow - age;
        await ExecuteAsync("""
            INSERT INTO identity.otp_challenges (id, phone_e164, purpose, code_hash, channel, expires_at, created_at)
            VALUES (@id, @phone, 'LOGIN', '\x00'::bytea, 'SMS', @expiresAt, @createdAt)
            """, new { id, phone = AuthTestHost.NewPhone(), expiresAt = createdAt.AddMinutes(5), createdAt });
        return id;
    }

    private async Task<Guid> SeedLookupAsync(Guid staffUserId, TimeSpan ago)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO identity.staff_user_lookups (id, staff_user_id, looked_up_at) VALUES (@id, @staffUserId, @at)
            """, new { id, staffUserId, at = _clock.UtcNow - ago });
        return id;
    }

    private async Task<Guid> SeedSessionAsync(Guid userId, TimeSpan refreshExpiredAgo)
    {
        var id = Guid.CreateVersion7();
        var refreshExpiresAt = _clock.UtcNow - refreshExpiredAgo;
        await ExecuteAsync("""
            INSERT INTO identity.sessions (id, user_id, access_token_hash, refresh_token_hash, refresh_family_id,
              client_type, access_expires_at, refresh_expires_at)
            VALUES (@id, @userId, @hash, @hash, @id, 'WEB', @refreshExpiresAt, @refreshExpiresAt)
            """, new { id, userId, hash = Guid.NewGuid().ToByteArray(), refreshExpiresAt });
        return id;
    }

    private async Task<Guid> SeedGrantAsync(Guid sessionId, Guid challengeId, TimeSpan expiresIn)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO identity.step_up_grants (id, session_id, purpose, otp_challenge_id, expires_at, token_hash)
            VALUES (@id, @sessionId, 'ACCOUNT_DELETION', @challengeId, @expiresAt, @hash)
            """, new
        {
            id, sessionId, challengeId, expiresAt = _clock.UtcNow + expiresIn,
            hash = Guid.NewGuid().ToByteArray()
        });
        return id;
    }

    private async Task<Guid> SeedExportAsync(Guid userId, TimeSpan expiresIn)
    {
        var requestId = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO identity.deletion_requests (id, user_id, kind, status)
            VALUES (@requestId, @userId, 'DATA_EXPORT', 'COMPLETED');
            INSERT INTO identity.data_exports (request_id, user_id, content_ciphertext, key_version, expires_at)
            VALUES (@requestId, @userId, '\x00'::bytea, 1, @expiresAt);
            """, new { requestId, userId, expiresAt = _clock.UtcNow + expiresIn });
        return requestId;
    }

    private async Task<string> SeedIdempotencyKeyAsync(TimeSpan expiresIn)
    {
        var key = Guid.CreateVersion7().ToString();
        await ExecuteAsync("""
            INSERT INTO platform.idempotency_keys (scope, key, method, path, request_hash, status, expires_at)
            VALUES (@scope, @key, 'POST', '/test', '\x00'::bytea, 'COMPLETED', @expiresAt)
            """, new { scope = Guid.CreateVersion7().ToString(), key, expiresAt = _clock.UtcNow + expiresIn });
        return key;
    }

    private async Task<Guid> SeedJobAsync(string status, TimeSpan age, bool withAttempt = false)
    {
        var id = Guid.CreateVersion7();
        var updatedAt = _clock.UtcNow - age;
        await ExecuteAsync("""
            INSERT INTO platform.jobs (id, queue, type, payload, status, run_at, updated_at, created_at)
            VALUES (@id, 'default', @type, '{}'::jsonb, @status, @updatedAt, @updatedAt, @updatedAt)
            """, new { id, type = $"test.retention.{Guid.NewGuid():N}", status, updatedAt });
        if (withAttempt)
            await ExecuteAsync("""
                INSERT INTO platform.job_attempts (id, job_id, attempt, started_at, finished_at, outcome)
                VALUES (@attemptId, @id, 1, @updatedAt, @updatedAt, 'SUCCEEDED')
                """, new { attemptId = Guid.CreateVersion7(), id, updatedAt });
        return id;
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<bool> ExistsAsync(string table, Guid id, string idColumn = "id")
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<bool>(
            $"SELECT EXISTS (SELECT 1 FROM {table} WHERE {idColumn} = @id)", new { id });
    }

    private async Task<int> CountAsync(string sql, Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(sql, new { id });
    }

    private async Task<int> CountJobsAsync(string type)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.jobs WHERE type = @type",
            new { type });
    }

    private sealed class ErrorCountingLogger(int errorsToWaitFor) : ILogger<RecurringJobScheduler>
    {
        private readonly TaskCompletionSource _enoughErrors = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _errorCount;

        public int ErrorCount => _errorCount;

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
