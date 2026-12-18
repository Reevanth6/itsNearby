using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Worker;

/// <summary>
/// What the job runner counts (ST-082 design §11): <c>dead_letter_count</c> (ARC-04.10; the dead letters alert takes
/// its <c>increase()</c>, which survives a restart), and <c>job_runs_total{type,outcome}</c>, from which a scheduled
/// type with no successful run in two of its periods is a missed job, without reading the job rows the purge removes
/// (lesson BUG-014). Each scheduled type's success series starts at 0 when the worker starts, so the first success is
/// an increase too and a type that never succeeds still has a series to alert on.
/// </summary>
public sealed class JobMetrics : IStartsAtZero
{
    public const string DeadLetterCount = "dead_letter_count";
    public const string JobRunsTotal = "job_runs_total";
    public const string TypeTag = "type";
    public const string OutcomeTag = "outcome";

    /// <summary>
    /// A scheduled type's period, so the stuck job rule can read "no success in two periods" for each period it
    /// covers (<c>infra/observability/alerting/rules.yaml</c>); other types' runs have none.
    /// </summary>
    public const string PeriodTag = "period";

    /// <summary>The periods the stuck job rule covers; a schedule with another period refuses to start.</summary>
    public static readonly IReadOnlyList<string> AlertedPeriods = ["5m", "10m", "1h", "1d"];

    private readonly Counter<long> _deadLetters;
    private readonly Counter<long> _runs;
    private readonly RecurringJob[] _schedules;
    private readonly Dictionary<string, string> _periods;

    public JobMetrics(IMeterFactory meters, IEnumerable<RecurringJob> schedules)
    {
        _schedules = schedules.ToArray();
        _periods = _schedules.ToDictionary(schedule => schedule.Type, schedule => PeriodOf(schedule.Interval));
        var meter = meters.Create(DatabaseGaugeSampler.MeterName);
        _deadLetters = meter.CreateCounter<long>(DeadLetterCount, "{job}",
            "Jobs moved to platform.dead_letters after their last attempt (ARC-04.10).");
        _runs = meter.CreateCounter<long>(JobRunsTotal, "{run}", "Job runs, by job type and outcome.");
    }

    public void RecordZeros()
    {
        _deadLetters.Add(0);
        foreach (var schedule in _schedules) _runs.Add(0, TagsOf(schedule.Type, JobRunOutcomes.Succeeded));
    }

    public void RecordRun(string jobType, string outcome) => _runs.Add(1, TagsOf(jobType, outcome));

    public void RecordDeadLetter() => _deadLetters.Add(1);

    /// <summary>
    /// "5m", "10m", "1h" or "1d"; throws for a period no rule reads, so a new one is added to the rule first.
    /// </summary>
    public static string PeriodOf(TimeSpan interval)
    {
        var period = interval.TotalDays % 1 == 0 ? $"{interval.TotalDays}d"
            : interval.TotalHours % 1 == 0 ? $"{interval.TotalHours}h" : $"{interval.TotalMinutes}m";
        return AlertedPeriods.Contains(period) ? period
            : throw new InvalidOperationException($"No stuck job rule reads a schedule every {interval}: add one to " +
                "infra/observability/alerting/rules.yaml and to JobMetrics.AlertedPeriods.");
    }

    // Arrays, not collection expressions: a collection expression typed as the returned span may live on the stack.
    private ReadOnlySpan<KeyValuePair<string, object?>> TagsOf(string jobType, string outcome) =>
        _periods.TryGetValue(jobType, out var period)
            ? new[]
            {
                MetricTags.Of(TypeTag, jobType), MetricTags.Of(OutcomeTag, outcome), MetricTags.Of(PeriodTag, period)
            }
            : new[] { MetricTags.Of(TypeTag, jobType), MetricTags.Of(OutcomeTag, outcome) };
}

/// <summary>The outcomes <c>job_runs_total</c> counts.</summary>
public static class JobRunOutcomes
{
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Dead = "dead";

    /// <summary>Another worker took over the expired lease, so this run's writes were rolled back.</summary>
    public const string LeaseLost = "lease_lost";
}
