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
public sealed class JobMetrics
{
    public const string DeadLetterCount = "dead_letter_count";
    public const string JobRunsTotal = "job_runs_total";
    public const string TypeTag = "type";
    public const string OutcomeTag = "outcome";

    private readonly Counter<long> _deadLetters;
    private readonly Counter<long> _runs;

    public JobMetrics(IMeterFactory meters, IEnumerable<RecurringJob> schedules)
    {
        var meter = meters.Create(DatabaseGaugeSampler.MeterName);
        _deadLetters = meter.CreateCounter<long>(DeadLetterCount, "{job}",
            "Jobs moved to platform.dead_letters after their last attempt (ARC-04.10).");
        _runs = meter.CreateCounter<long>(JobRunsTotal, "{run}", "Job runs, by job type and outcome.");
        _deadLetters.Add(0);
        foreach (var schedule in schedules) _runs.Add(0, TagsOf(schedule.Type, JobRunOutcomes.Succeeded));
    }

    public void RecordRun(string jobType, string outcome) => _runs.Add(1, TagsOf(jobType, outcome));

    public void RecordDeadLetter() => _deadLetters.Add(1);

    private static ReadOnlySpan<KeyValuePair<string, object?>> TagsOf(string jobType, string outcome) =>
        new[] { MetricTags.Of(TypeTag, jobType), MetricTags.Of(OutcomeTag, outcome) };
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
