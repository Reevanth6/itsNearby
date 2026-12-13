using System.Globalization;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// The months of <c>analytics.analytics_events</c> (03 §3.9, ST-041): one partition a UTC month, named
/// <c>analytics_events_yYYYYmMM</c>. Migration 0036 made the first three by the same rule.
/// </summary>
public static class EventPartitions
{
    /// <summary>How many months, from the current one, always exist.</summary>
    public const int MonthsAhead = 3;

    /// <summary>The first day (UTC) of the month of <paramref name="now"/> and of the months after it.</summary>
    public static IReadOnlyList<DateTimeOffset> MonthsFrom(DateTimeOffset now)
    {
        var month = new DateTimeOffset(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return Enumerable.Range(0, MonthsAhead).Select(month.AddMonths).ToList();
    }

    public static string NameOf(DateTimeOffset monthStart) =>
        string.Create(CultureInfo.InvariantCulture, $"analytics_events_y{monthStart:yyyy}m{monthStart:MM}");
}

/// <summary>
/// ARC-04.8 daily: makes the months <see cref="EventPartitions.MonthsFrom"/> names if missing, and drops each month
/// that ended more than <see cref="AnalyticsOptions.RawEventRetentionDays"/> ago, so raw events live 90 to about 120
/// days.
/// A month is made as a table of its own and attached (<c>SHARE UPDATE EXCLUSIVE</c> on the parent; it is empty, so
/// nothing is scanned), so click inserts don't queue behind it. A drop takes <c>ACCESS EXCLUSIVE</c> briefly, under a
/// 1 s lock timeout: past it the job fails and runs again the next day (architect review ST-041, CS-45). Two workers
/// running it are one after the other (the job's row), and a repeat finds nothing to do.
/// </summary>
public sealed class EventPartitionMaintenance(IClock clock, AnalyticsOptions options) : IJobHandler
{
    public const string JobTypeName = "analytics.partition-maintenance";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    // The months attached now, with their upper bounds, read from the catalog.
    private const string MonthsSql = """
        SELECT child.relname AS name,
               (regexp_match(pg_get_expr(child.relpartbound, child.oid), 'TO \(''([^'']*)''\)'))[1]::timestamptz
                 AS endsAt
        FROM pg_inherits link
        JOIN pg_class child ON child.oid = link.inhrelid
        JOIN pg_class parent ON parent.oid = link.inhparent
        JOIN pg_namespace schema ON schema.oid = parent.relnamespace
        WHERE schema.nspname = 'analytics' AND parent.relname = 'analytics_events'
        """;

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var attached = (await job.Connection.QueryAsync<AttachedMonth>(
            new CommandDefinition(MonthsSql, transaction: job.Transaction, cancellationToken: ct))).ToList();
        var names = attached.Select(month => month.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var monthStart in EventPartitions.MonthsFrom(now))
        {
            var name = EventPartitions.NameOf(monthStart);
            if (!names.Contains(name)) await AttachAsync(job, name, monthStart, ct);
        }

        var keptSince = now.AddDays(-options.RawEventRetentionDays).UtcDateTime;
        foreach (var expired in attached.Where(month => month.EndsAt <= keptSince))
            await ExecuteAsync(job, $"""
                SET LOCAL lock_timeout = '1s';
                DROP TABLE IF EXISTS analytics.{expired.Name};
                """, ct);
    }

    private static Task AttachAsync(JobExecution job, string name, DateTimeOffset monthStart, CancellationToken ct)
    {
        var from = monthStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = monthStart.AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // The names and bounds come from the clock, never from input; the bounds must be literals in DDL.
        return ExecuteAsync(job, $"""
            CREATE TABLE IF NOT EXISTS analytics.{name}
              (LIKE analytics.analytics_events INCLUDING DEFAULTS INCLUDING CONSTRAINTS);
            ALTER TABLE analytics.{name} ADD CONSTRAINT ck_{name}_month
              CHECK (occurred_at >= '{from} 00:00:00+00' AND occurred_at < '{to} 00:00:00+00');
            ALTER TABLE analytics.analytics_events ATTACH PARTITION analytics.{name}
              FOR VALUES FROM ('{from} 00:00:00+00') TO ('{to} 00:00:00+00');
            """, ct);
    }

    private static Task ExecuteAsync(JobExecution job, string sql, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition(sql, transaction: job.Transaction, cancellationToken: ct));

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed record AttachedMonth(string Name, DateTime EndsAt);
}
