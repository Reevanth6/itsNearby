using System.Diagnostics;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Analytics;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The raw analytics events' months (ST-041, 03 §3.9, architect review §10): the job keeps this month and the next two
/// and drops months that ended past the retention. Each test runs the job in a transaction it rolls back, so the
/// months migration 0036 made stay for the other tests (DDL is transactional in Postgres).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EventPartitionMaintenanceTests(PostgresFixture database)
{
    [Fact]
    public async Task The_migration_made_the_months_the_job_would_make_now()
    {
        // One rule for both (EventPartitions.MonthsFrom): the job's first run finds them made.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var months = await MonthsAsync(connection, null);

        Assert.Superset(EventPartitions.MonthsFrom(DateTimeOffset.UtcNow).Select(EventPartitions.NameOf).ToHashSet(),
            months.ToHashSet());
    }

    [Fact]
    public async Task Months_ahead_are_attached_once_and_a_second_run_does_nothing()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var inTwoYears = DateTimeOffset.UtcNow.AddYears(2);

        await RunAsync(connection, transaction, inTwoYears);
        var afterFirst = await MonthsAsync(connection, transaction);
        await RunAsync(connection, transaction, inTwoYears);

        var expected = EventPartitions.MonthsFrom(inTwoYears).Select(EventPartitions.NameOf).ToList();
        Assert.Superset(expected.ToHashSet(), afterFirst.ToHashSet());
        Assert.Equal(afterFirst, await MonthsAsync(connection, transaction));
        // An event in an attached month is stored.
        await connection.ExecuteAsync("""
            INSERT INTO analytics.analytics_events (id, occurred_at, event_name, anon_session_id)
            VALUES (gen_random_uuid(), @at, 'CALL_CLICK', gen_random_uuid())
            """, new { at = inTwoYears }, transaction);
    }

    [Fact]
    public async Task Months_that_ended_past_the_retention_are_dropped_and_newer_ones_kept()
    {
        // OD-11 provisional 90 days: at 200 days from now, today's three months ended more than 90 days ago.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var today = EventPartitions.MonthsFrom(DateTimeOffset.UtcNow).Select(EventPartitions.NameOf).ToList();
        var later = DateTimeOffset.UtcNow.AddDays(200);

        await RunAsync(connection, transaction, later);

        var months = await MonthsAsync(connection, transaction);
        Assert.Empty(months.Intersect(today));
        Assert.Superset(EventPartitions.MonthsFrom(later).Select(EventPartitions.NameOf).ToHashSet(),
            months.ToHashSet());
    }

    [Fact]
    public async Task A_drop_gives_up_within_its_lock_timeout_while_a_reader_holds_the_table()
    {
        // CS-45, architect review ST-041: the drop's ACCESS EXCLUSIVE waits at most 1 s, so inserts don't queue long.
        await using var reader = await database.DataSource.OpenConnectionAsync();
        await using var reading = await reader.BeginTransactionAsync();
        await reader.ExecuteAsync("LOCK TABLE analytics.analytics_events IN ACCESS SHARE MODE", transaction: reading);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var timer = Stopwatch.StartNew();

        var failure = await Assert.ThrowsAsync<PostgresException>(() =>
            RunAsync(connection, transaction, DateTimeOffset.UtcNow.AddDays(200)));

        Assert.Equal(PostgresErrorCodes.LockNotAvailable, failure.SqlState);
        Assert.InRange(timer.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    private static Task RunAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset now)
    {
        var clock = new TestClock();
        clock.Advance(now - clock.UtcNow);
        var job = new JobExecution(Guid.NewGuid(), EventPartitionMaintenance.JobTypeName, "{}", 1, null, connection,
            transaction);
        return new EventPartitionMaintenance(clock, new AnalyticsOptions()).HandleAsync(job, CancellationToken.None);
    }

    private static async Task<List<string>> MonthsAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction) =>
        (await connection.QueryAsync<string>("""
            SELECT child.relname FROM pg_inherits link
            JOIN pg_class child ON child.oid = link.inhrelid
            WHERE link.inhparent = 'analytics.analytics_events'::regclass ORDER BY child.relname
            """, transaction: transaction)).ToList();
}
