using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Support;
using ItsNearby.Modules.Trust;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-082 slice 2 (design §11, architect review A-4): the worker's database gauges. The sampler reads every source in
/// the background and the gauges report what it kept, so collecting never queries; a failing source reports nothing
/// while the others still do; through an outage the pace stays and the log has one error and one recovery line
/// (BUG-016). Each source's SQL runs against the migrated database. Tests of this collection run one at a time, so
/// the rows a test adds are the only change between its two reads.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DatabaseGaugeTests(PostgresFixture database) : IDisposable
{
    private readonly MetricCapture _metrics = new();
    private readonly TestClock _clock = new();
    private readonly RecordingLogger _logger = new();

    public void Dispose() => _metrics.Dispose();

    [Fact]
    public async Task Gauges_report_what_the_last_sample_read_without_querying_when_collected()
    {
        var source = new FakeSource("fake", "test_gauge");
        var sampler = Sampler(database.DataSource, source);

        var beforeSample = Observed("test_gauge");
        await sampler.SampleAsync(CancellationToken.None);
        source.Value = 7;
        var afterSample = Observed("test_gauge");

        Assert.Empty(beforeSample);
        Assert.Equal([5d], afterSample);
        Assert.Equal(1, source.Reads);
        Assert.Equal(["test"], _metrics.Observe("test_gauge").Select(gauge => (string)gauge.Tags["label"]!));
    }

    [Fact]
    public async Task A_failing_source_reports_nothing_while_the_others_report_and_the_sample_age_grows()
    {
        var failing = new FakeSource("failing", "failing_gauge");
        var working = new FakeSource("working", "working_gauge");
        var sampler = Sampler(database.DataSource, failing, working);
        await sampler.SampleAsync(CancellationToken.None);
        failing.Failure = new InvalidOperationException("relation does not exist");
        _clock.Advance(TimeSpan.FromSeconds(60));

        await sampler.SampleAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(30));

        Assert.Empty(Observed("failing_gauge"));
        Assert.Equal([5d], Observed("working_gauge"));
        Assert.Equal([90d], Observed(DatabaseGaugeSampler.SampleAgeGauge));
        var error = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Contains("failing", error.Message);
    }

    [Fact]
    public async Task A_second_source_that_starts_failing_during_an_outage_is_logged_too()
    {
        var first = new FakeSource("first", "first_gauge") { Failure = new InvalidOperationException("first") };
        var second = new FakeSource("second", "second_gauge");
        var sampler = Sampler(database.DataSource, first, second);
        await sampler.SampleAsync(CancellationToken.None);
        await sampler.SampleAsync(CancellationToken.None);

        second.Failure = new InvalidOperationException("second");
        await sampler.SampleAsync(CancellationToken.None);
        await sampler.SampleAsync(CancellationToken.None);

        Assert.Equal(["first", "second"], _logger.Entries.Select(entry => entry.Exception!.Message));
    }

    [Fact]
    public async Task Through_an_outage_the_pace_stays_and_the_log_says_it_once_and_once_more_when_it_ends()
    {
        // BUG-016 lesson: many rounds with the database away; the pace and the number of log entries are asserted.
        var source = new FakeSource("fake", "test_gauge") { Failure = new NpgsqlException("connection refused") };
        var waits = new RecordingTimeProvider(waitsToRecord: 8);
        var sampler = new DatabaseGaugeSampler(database.DataSource, [source], _metrics.Factory, _clock,
            _logger.For<DatabaseGaugeSampler>())
        { WaitTimeProvider = waits };
        using var stop = new CancellationTokenSource();

        await sampler.StartAsync(stop.Token);
        var paces = await waits.WaitForAllAsync();
        await sampler.StopAsync(CancellationToken.None);
        source.Failure = null;
        await sampler.SampleAsync(CancellationToken.None);

        Assert.All(paces, wait => Assert.Equal(60, wait));
        Assert.True(source.Reads >= 8);
        Assert.Equal([LogLevel.Error, LogLevel.Information], _logger.Entries.Select(entry => entry.Level));
        Assert.Matches("^Database gauges are read again after [0-9]+ failed samples$", _logger.Entries.Last().Message);
        Assert.Equal([5d], Observed("test_gauge"));
    }

    [Fact]
    public async Task A_database_that_cant_be_reached_leaves_every_gauge_empty_and_is_logged_once()
    {
        await using var unreachable = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1;Username=x;Database=x");
        var sampler = Sampler(unreachable, new FakeSource("fake", "test_gauge"));

        await sampler.SampleAsync(CancellationToken.None);
        await sampler.SampleAsync(CancellationToken.None);

        Assert.Empty(Observed("test_gauge"));
        Assert.Empty(Observed(DatabaseGaugeSampler.SampleAgeGauge));
        Assert.Single(_logger.Entries);
    }

    [Fact]
    public async Task A_stop_during_a_sample_keeps_the_last_values_and_logs_nothing()
    {
        var source = new FakeSource("fake", "test_gauge");
        var sampler = Sampler(database.DataSource, source);
        await sampler.SampleAsync(CancellationToken.None);
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();

        await sampler.SampleAsync(stopping.Token);

        Assert.Equal([5d], Observed("test_gauge"));
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void Two_sources_or_gauges_of_one_name_are_refused_at_start()
    {
        // A source can't take the name a failed connection is reported under, or one would hide the other.
        Assert.Throws<InvalidOperationException>(() =>
            Sampler(database.DataSource, new FakeSource("<connection>", "a_gauge")));
        Assert.Throws<InvalidOperationException>(() =>
            Sampler(database.DataSource, new FakeSource("same", "a_gauge"), new FakeSource("same", "b_gauge")));
        Assert.Throws<InvalidOperationException>(() =>
            Sampler(database.DataSource, new FakeSource("a", "same_gauge"), new FakeSource("b", "same_gauge")));
    }

    [Fact]
    public async Task Each_source_reads_in_a_read_only_transaction_with_a_statement_timeout()
    {
        var source = new SettingsSource();

        await Sampler(database.DataSource, source).SampleAsync(CancellationToken.None);

        Assert.Equal(("on", $"{DatabaseGaugeSampler.StatementTimeoutMs / 1000}s"), source.Settings);
    }

    [Fact]
    public async Task The_outbox_gauges_count_unpublished_events_and_the_age_of_the_oldest()
    {
        var before = await ReadAsync(new PlatformGauges(Queues(), _logger.For<PlatformGauges>()));
        await ExecuteAsync("""
            INSERT INTO platform.outbox_events (id, type, aggregate_type, aggregate_id, payload, correlation_id,
                                                occurred_at, published_at)
            VALUES (gen_random_uuid(), 'Test.Gauge', 'Test', gen_random_uuid(), '{}', gen_random_uuid(),
                    @oldest, NULL),
                   (gen_random_uuid(), 'Test.Gauge', 'Test', gen_random_uuid(), '{}', gen_random_uuid(),
                    @oldest, @oldest)
            """, new { oldest = _clock.UtcNow.AddYears(-10) });

        var after = await ReadAsync(new PlatformGauges(Queues(), _logger.For<PlatformGauges>()));
        await ExecuteAsync("DELETE FROM platform.outbox_events WHERE type = 'Test.Gauge'", new { });

        Assert.Equal(1,
            Value(after, PlatformGauges.OutboxPendingCount) - Value(before, PlatformGauges.OutboxPendingCount));
        Assert.Equal((_clock.UtcNow - _clock.UtcNow.AddYears(-10)).TotalSeconds,
            Value(after, PlatformGauges.OutboxOldestPendingSeconds), precision: 0);
    }

    [Fact]
    public async Task The_job_gauges_count_due_jobs_by_queue_and_report_0_for_a_queue_with_none()
    {
        var queue = $"gauge-{Guid.CreateVersion7():N}";
        await ExecuteAsync("""
            INSERT INTO platform.jobs (id, queue, type, payload, status, run_at)
            VALUES (gen_random_uuid(), @queue, 'test.gauge', '{}', 'QUEUED', @dueAt),
                   (gen_random_uuid(), @queue, 'test.gauge', '{}', 'QUEUED', @dueAt + interval '1 minute'),
                   (gen_random_uuid(), @queue, 'test.gauge', '{}', 'QUEUED', @later),
                   (gen_random_uuid(), @queue, 'test.gauge', '{}', 'SUCCEEDED', @dueAt)
            """, new { queue, dueAt = _clock.UtcNow.AddMinutes(-10), later = _clock.UtcNow.AddMinutes(5) });

        var readings = await ReadAsync(new PlatformGauges(Queues("idle"), _logger.For<PlatformGauges>()));
        await ExecuteAsync("DELETE FROM platform.jobs WHERE queue = @queue", new { queue });

        Assert.Equal((2, 600), (Value(readings, PlatformGauges.JobQueueDepth, queue),
            Value(readings, PlatformGauges.JobOldestAgeSeconds, queue)));
        Assert.Equal((0, 0), (Value(readings, PlatformGauges.JobQueueDepth, "idle"),
            Value(readings, PlatformGauges.JobOldestAgeSeconds, "idle")));
    }

    [Fact]
    public async Task Jit_turned_on_is_reported_and_warned_about_once_until_it_turns_off_again()
    {
        // ST-084, ADR-16: migration 0020 turns JIT off for the database; a session that has it on is reported.
        var gauges = new PlatformGauges(Queues(), _logger.For<PlatformGauges>());

        var off = Value(await ReadAsync(gauges), PlatformGauges.PostgresJitOn);
        var on = await ReadAsync(gauges, "SET LOCAL jit = on");
        await ReadAsync(gauges, "SET LOCAL jit = on");
        await ReadAsync(gauges);
        await ReadAsync(gauges, "SET LOCAL jit = on");

        Assert.Equal((0, 1), (off, Value(on, PlatformGauges.PostgresJitOn)));
        Assert.Equal(2, _logger.Entries.Count(entry => entry.Level == LogLevel.Warning));
    }

    [Fact]
    public void Each_source_has_its_own_name()
    {
        // The sampler refuses two sources of one name, and its log names the source that failed.
        IDatabaseGaugeSource[] sources =
            [new PlatformGauges(Queues(), _logger.For<PlatformGauges>()), new AuditPartitionGauge(),
                new GrievanceSlaGauge(), new ReportsOverdueGauge()];

        Assert.Equal(["platform", "audit", "grievances", "reports"], sources.Select(source => source.Name));
        Assert.Equal([AuditPartitionGauge.MonthsAhead], sources[1].Gauges.Select(gauge => gauge.Name));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(-1, -1)]
    public async Task Audit_partitions_ahead_count_the_months_after_the_current_one(int monthsFromNow, int expected)
    {
        // ST-090: maintenance keeps 3 months from the current one; the alert fires below 2. The months are made in
        // a year no other test reaches, in a transaction that is rolled back, so the shared database keeps none.
        var maintainedAt = new DateTimeOffset(2090, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await AuditPartitionMaintenance.Months.MaintainAsync(connection, transaction, maintainedAt,
            DateTimeOffset.UnixEpoch, AuditPartitionMaintenance.TruncateGuardOf, CancellationToken.None);

        var readings = await new AuditPartitionGauge().ReadAsync(connection, transaction,
            maintainedAt.AddMonths(monthsFromNow).AddDays(10), CancellationToken.None);

        Assert.Equal(expected, Value(readings, AuditPartitionGauge.MonthsAhead));
    }

    [Fact]
    public async Task Grievance_sla_breaches_count_open_tickets_past_each_date()
    {
        var gauge = new GrievanceSlaGauge();
        var before = await ReadAsync(gauge);
        var now = _clock.UtcNow;
        await InsertGrievanceAsync(acknowledgeBy: now.AddHours(-1), resolveBy: now.AddDays(1), acknowledgedAt: null);
        await InsertGrievanceAsync(acknowledgeBy: now.AddDays(-20), resolveBy: now.AddDays(-5), acknowledgedAt: now);
        await InsertGrievanceAsync(acknowledgeBy: now.AddDays(-20), resolveBy: now.AddDays(-5), acknowledgedAt: null,
            decidedAt: now);
        await InsertGrievanceAsync(acknowledgeBy: now.AddHours(1), resolveBy: now.AddDays(15), acknowledgedAt: null);

        var after = await ReadAsync(gauge);

        Assert.Equal(1,
            Breaches(after, GrievanceSlaGauge.Acknowledge) - Breaches(before, GrievanceSlaGauge.Acknowledge));
        Assert.Equal(1, Breaches(after, GrievanceSlaGauge.Resolve) - Breaches(before, GrievanceSlaGauge.Resolve));
    }

    private DatabaseGaugeSampler Sampler(NpgsqlDataSource dataSource, params IDatabaseGaugeSource[] sources) =>
        new(dataSource, sources, _metrics.Factory, _clock, _logger.For<DatabaseGaugeSampler>());

    private double[] Observed(string gauge) =>
        _metrics.Observe(gauge).Select(measurement => measurement.Value).ToArray();

    private static JobQueues Queues(params string[] extraQueues) => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(new[] { Jobs.DefaultQueue }.Concat(extraQueues)
            .Select(queue => KeyValuePair.Create($"{JobQueues.Section}:{queue}", (string?)"1")))
        .Build());

    private async Task<IReadOnlyList<GaugeReading>> ReadAsync(IDatabaseGaugeSource source, string? setting = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (setting is not null) await connection.ExecuteAsync(setting, transaction: transaction);
        return await source.ReadAsync(connection, transaction, _clock.UtcNow, CancellationToken.None);
    }

    private static double Value(IReadOnlyList<GaugeReading> readings, string gauge, string? queue = null) =>
        readings.Single(reading => reading.Name == gauge
            && (queue is null || reading.Tags.Contains(MetricTags.Of(PlatformGauges.QueueTag, queue)))).Value;

    private static double Breaches(IReadOnlyList<GaugeReading> readings, string kind) =>
        readings.Single(reading => reading.Tags.Contains(MetricTags.Of(GrievanceSlaGauge.KindTag, kind))).Value;

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private Task InsertGrievanceAsync(DateTimeOffset acknowledgeBy, DateTimeOffset resolveBy,
        DateTimeOffset? acknowledgedAt, DateTimeOffset? decidedAt = null) => ExecuteAsync("""
        INSERT INTO support.grievances (id, ticket_number, category, status, acknowledge_by, resolve_by,
                                        acknowledged_at, decided_at, created_at)
        VALUES (gen_random_uuid(), @ticket, 'OTHER', CASE WHEN @decidedAt IS NULL THEN 'RECEIVED' ELSE 'RESOLVED' END,
                @acknowledgeBy, @resolveBy, @acknowledgedAt, @decidedAt, @createdAt)
        """, new
        {
            ticket = "GRV-" + string.Concat(Enumerable.Range(0, 8).Select(_ => "ABCDEFGHJKMNPQRSTUVWXYZ23456789"[
                Random.Shared.Next(31)])),
            acknowledgeBy, resolveBy, acknowledgedAt, decidedAt, createdAt = acknowledgeBy.AddDays(-1)
        });

    private sealed class FakeSource(string name, string gauge) : IDatabaseGaugeSource
    {
        public double Value { get; set; } = 5;
        public Exception? Failure { get; set; }
        public int Reads { get; private set; }

        public string Name => name;

        public IReadOnlyList<GaugeDefinition> Gauges { get; } = [new(gauge, "1", "A test gauge.")];

        public Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
            DateTimeOffset now, CancellationToken ct)
        {
            Reads++;
            if (Failure is not null) throw Failure;
            return Task.FromResult<IReadOnlyList<GaugeReading>>(
                [GaugeReading.Of(gauge, Value, MetricTags.Of("label", "test"))]);
        }
    }

    private sealed class SettingsSource : IDatabaseGaugeSource
    {
        public (string ReadOnly, string StatementTimeout) Settings { get; private set; }

        public string Name => "settings";

        public IReadOnlyList<GaugeDefinition> Gauges => [];

        public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
            NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
        {
            Settings = await connection.QuerySingleAsync<(string, string)>(
                "SELECT current_setting('transaction_read_only'), current_setting('statement_timeout')",
                transaction: transaction);
            return [];
        }
    }
}
