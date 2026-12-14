using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// The months of <c>analytics.analytics_events</c> (03 §3.9, ST-041): one partition a UTC month, named
/// <c>analytics_events_yYYYYmMM</c> (<see cref="MonthlyPartitions"/>). Migration 0036 made the first three by the same
/// rule.
/// </summary>
public static class EventPartitions
{
    public static readonly MonthlyPartitions Months = new("analytics", "analytics_events");

    /// <summary>How many months, from the current one, always exist.</summary>
    public const int MonthsAhead = MonthlyPartitions.MonthsAhead;

    /// <summary>The first day (UTC) of the month of <paramref name="now"/> and of the months after it.</summary>
    public static IReadOnlyList<DateTimeOffset> MonthsFrom(DateTimeOffset now) => MonthlyPartitions.MonthsFrom(now);

    public static string NameOf(DateTimeOffset monthStart) => Months.NameOf(monthStart);
}

/// <summary>
/// ARC-04.8 daily: makes the months <see cref="EventPartitions.MonthsFrom"/> names if missing, and drops each month
/// that ended more than <see cref="AnalyticsOptions.RawEventRetentionDays"/> ago, so raw events live 90 to about 120
/// days (<see cref="MonthlyPartitions"/> for the locks). Two workers running it are one after the other (the job's
/// row), and a repeat finds nothing to do.
/// </summary>
public sealed class EventPartitionMaintenance(IClock clock, AnalyticsOptions options) : IJobHandler
{
    public const string JobTypeName = "analytics.partition-maintenance";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return EventPartitions.Months.MaintainAsync(job.Connection, job.Transaction, now,
            now.AddDays(-options.RawEventRetentionDays), afterCreate: null, ct);
    }
}
