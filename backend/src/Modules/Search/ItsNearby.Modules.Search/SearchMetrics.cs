using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Modules.Search;

/// <summary>
/// What search gives up while the database is slow (ST-082 slice 2; ST-033, ST-084, DEC-025), counted so production
/// shows it, not only the log the perf gate reads (<c>perf/lib/log-readers.sh</c>):
/// <list type="bullet">
/// <item><c>search_best_effort_skipped_total{work}</c>: a write or read search does without (history, a zero-result
/// count, a searched name, an interpretation sample, the recents of suggestions);</item>
/// <item><c>search_probe_fallbacks_total</c>: the radius probe ran out of time (07 SR-7);</item>
/// <item><c>search_refused_total</c>: a search answered 503 as too busy (DEC-025 item 2).</item>
/// </list>
/// Every series exists at 0 from the start (<see cref="MetricRegistration.AddInstrumentsAtStart{T}"/>).
/// </summary>
public sealed class SearchMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Search";
    public const string BestEffortSkipped = "search_best_effort_skipped_total";
    public const string ProbeFallbacks = "search_probe_fallbacks_total";
    public const string Refused = "search_refused_total";
    public const string WorkTag = "work";

    private readonly Counter<long> _skipped;
    private readonly Counter<long> _probeFallbacks;
    private readonly Counter<long> _refused;

    public SearchMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _skipped = meter.CreateCounter<long>(BestEffortSkipped, "{skip}",
            "Best-effort search work skipped because the database was slow or failed, by work (ST-033).");
        _probeFallbacks = meter.CreateCounter<long>(ProbeFallbacks, "{search}",
            "Searches whose radius probe ran out of time and fell back to a fixed radius (07 SR-7).");
        _refused = meter.CreateCounter<long>(Refused, "{search}",
            "Searches refused as too busy (DEC-025).");
    }

    public void RecordZeros()
    {
        foreach (var work in BestEffortWork.All) _skipped.Add(0, MetricTags.Of(WorkTag, work));
        _probeFallbacks.Add(0);
        _refused.Add(0);
    }

    public void RecordSkipped(string work) => _skipped.Add(1, MetricTags.Of(WorkTag, work));

    public void RecordProbeFallback() => _probeFallbacks.Add(1);

    public void RecordRefused() => _refused.Add(1);
}

/// <summary>The work <c>search_best_effort_skipped_total</c> counts.</summary>
public static class BestEffortWork
{
    public const string History = "history";
    public const string ZeroResultCount = "zero_result_count";
    public const string SearchedName = "searched_name";
    public const string InterpretationSample = "interpretation_sample";
    public const string Recents = "recents";

    public static readonly IReadOnlyList<string> All =
        [History, ZeroResultCount, SearchedName, InterpretationSample, Recents];
}
