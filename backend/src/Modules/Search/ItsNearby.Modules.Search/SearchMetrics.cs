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
/// <item><c>search_refused_total</c>: a search answered 503 as too busy (DEC-025 item 2);</item>
/// <item><c>search_interpretation_failures_total</c>: a search whose words could not be read, answered with a plain
/// keyword search (07 SR-7);</item>
/// <item><c>search_exact_model_total{outcome, keys}</c>: a search that looked up its brand and model (07 SR-4, ST-060
/// design §23.14 item 8), <c>hit</c> when its answer holds one of those offers, by how many keys it looked up.</item>
/// <item><c>search_second_looks_total{outcome}</c>: a search that found nothing was repeated with other words
/// (DEC-110): <c>hit</c>, <c>miss</c>, or <c>late</c> when its time ran out.</item>
/// </list>
/// Every series exists at 0 from the start (<see cref="MetricRegistration.AddInstrumentsAtStart{T}"/>).
/// </summary>
public sealed class SearchMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Search";
    public const string BestEffortSkipped = "search_best_effort_skipped_total";
    public const string ProbeFallbacks = "search_probe_fallbacks_total";
    public const string Refused = "search_refused_total";
    public const string InterpretationFailures = "search_interpretation_failures_total";
    public const string ExactModels = "search_exact_model_total";
    public const string SecondLooks = "search_second_looks_total";
    public const string WorkTag = "work";
    public const string OutcomeTag = "outcome";
    public const string KeysTag = "keys";
    public const string Hit = "hit";
    public const string Miss = "miss";
    public const string Late = "late";

    /// <summary>
    /// The <c>keys</c> values: 1, 2 and <c>3_or_more</c> (<c>Search:Query:MaxModelKeys</c> may be up to 10).
    /// </summary>
    private static readonly string[] KeyCounts = ["1", "2", "3_or_more"];

    private readonly Counter<long> _skipped;
    private readonly Counter<long> _probeFallbacks;
    private readonly Counter<long> _refused;
    private readonly Counter<long> _interpretationFailures;
    private readonly Counter<long> _exactModels;
    private readonly Counter<long> _secondLooks;

    public SearchMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _skipped = meter.CreateCounter<long>(BestEffortSkipped, "{skip}",
            "Best-effort search work skipped because the database was slow or failed, by work (ST-033).");
        _probeFallbacks = meter.CreateCounter<long>(ProbeFallbacks, "{search}",
            "Searches whose radius probe ran out of time and fell back to a fixed radius (07 SR-7).");
        _refused = meter.CreateCounter<long>(Refused, "{search}",
            "Searches refused as too busy (DEC-025).");
        _interpretationFailures = meter.CreateCounter<long>(InterpretationFailures, "{search}",
            "Searches whose words could not be read, answered with a plain keyword search (07 SR-7).");
        _exactModels = meter.CreateCounter<long>(ExactModels, "{search}",
            "Searches that looked up a brand and model, by whether their answer holds one (07 SR-4).");
        _secondLooks = meter.CreateCounter<long>(SecondLooks, "{search}",
            "Searches that found nothing and were repeated with other words, by what that found (DEC-110).");
    }

    public void RecordZeros()
    {
        foreach (var work in BestEffortWork.All) _skipped.Add(0, MetricTags.Of(WorkTag, work));
        _probeFallbacks.Add(0);
        _refused.Add(0);
        _interpretationFailures.Add(0);
        foreach (var outcome in new[] { Hit, Miss })
        {
            foreach (var keys in KeyCounts)
                _exactModels.Add(0, MetricTags.Of(OutcomeTag, outcome), MetricTags.Of(KeysTag, keys));
        }
        foreach (var outcome in new[] { Hit, Miss, Late }) _secondLooks.Add(0, MetricTags.Of(OutcomeTag, outcome));
    }

    public void RecordSkipped(string work) => _skipped.Add(1, MetricTags.Of(WorkTag, work));

    public void RecordProbeFallback() => _probeFallbacks.Add(1);

    public void RecordRefused() => _refused.Add(1);

    public void RecordUnreadQuery() => _interpretationFailures.Add(1);

    /// <param name="outcome"><see cref="Hit"/>, <see cref="Miss"/> or <see cref="Late"/>.</param>
    public void RecordSecondLook(string outcome) => _secondLooks.Add(1, MetricTags.Of(OutcomeTag, outcome));

    /// <summary>
    /// A search that ran the exact-model path, with at least one key (no key means the path didn't run).
    /// </summary>
    public void RecordExactModel(bool isHit, int keyCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(keyCount, 1);
        _exactModels.Add(1, MetricTags.Of(OutcomeTag, isHit ? Hit : Miss),
            MetricTags.Of(KeysTag, KeyCounts[Math.Min(keyCount, KeyCounts.Length) - 1]));
    }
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
