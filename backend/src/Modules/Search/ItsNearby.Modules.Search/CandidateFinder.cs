using System.Runtime.CompilerServices;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// A radius and its candidates: at most <see cref="SearchOptions.RankCandidateLimit"/> from the text, and the
/// exact-model offers within it, up to <see cref="SearchOptions.ModelCandidateLimit"/> more
/// (<see cref="ExactModels"/>).
/// </summary>
internal sealed record SearchRing(int RadiusKm, IReadOnlyList<SearchCandidate> Candidates)
{
    /// <summary>The text's candidates were cut at <see cref="SearchOptions.RankCandidateLimit"/>.</summary>
    public bool IsTextCut { get; init; }

    /// <summary>How many of the candidates the exact-model path found (07 SR-4).</summary>
    public int ExactModelCount { get; init; }

    /// <summary>The probe ran out of time (07 SR-7): a wider ring may hold more.</summary>
    public bool IsProbeFallback { get; init; }

    /// <summary>Set when the typed words found nothing, and these candidates are another look's (DEC-110).</summary>
    public SearchLook? SecondLook { get; init; }
}

/// <summary>The words searched for (null for a browse), and what retrieval looks for with them.</summary>
internal sealed record SearchLook(QueryInterpretation? Words, SearchPlan Plan);

/// <summary>
/// The looks to make, one after the other, when the typed words find nothing (DEC-110): the catalog's
/// <paramref name="OfCatalogWords"/>, then <see cref="OfListedWords"/>.
/// </summary>
internal sealed record SecondLooks(IEnumerable<SearchLook> OfCatalogWords)
{
    public static readonly SecondLooks None = new([]);

    public ListedWordsLook? OfListedWords { get; init; }
}

/// <summary>
/// A look that depends on which of <paramref name="AskedWords"/> the offers are named with (BUG-084):
/// <paramref name="LookWith"/> makes it of those, or null when it would be no other search.
/// </summary>
internal sealed record ListedWordsLook(
    IReadOnlyList<string> AskedWords, Func<IReadOnlySet<string>, SearchLook?> LookWith);

/// <summary>
/// Settles a search's radius and reads its candidates (LOC-03, 01 §3.4, 07 SR-2), over one connection. DEC-025: a
/// narrow ring (<see cref="IsReadAtOnce"/>) is read at once and counted from the candidates read, so a search whose
/// first ring is enough, as most are, reads its matches once, not once to count them and again to rank them. Wider
/// rings are counted together first (the probe), and only the one that is enough is read.
/// </summary>
internal sealed class CandidateFinder(
    ISearchDocumentStore store, SearchOptions options, SearchMetrics metrics, ILogger<CandidateFinder> logger)
{
    /// <summary>
    /// The candidates within <paramref name="fixedRadiusKm"/>, or without one in the first ring of the ladder that is
    /// enough (<see cref="SearchExpansion.IsEnough"/>), else in its last. Null when the database is too busy (DEC-025
    /// item 2): no connection within <see cref="SearchOptions.ConnectionWaitMs"/>, or the reads not done within
    /// <see cref="SearchOptions.ReadTimeoutMs"/> of getting it. A narrower ring already read is no answer then: it
    /// wasn't enough, and a page with little or nothing on it would say that little or nothing is near.
    /// When the last ring holds nothing, the <paramref name="secondLooks"/> are made one after the other until one
    /// finds something (DEC-110; design Docs/design/BUG-007-second-look.md §3), over the same connection and within the
    /// same time.
    /// </summary>
    public async Task<SearchRing?> FindAsync(SearchPlan plan, int? fixedRadiusKm, SecondLooks secondLooks,
        CancellationToken ct)
    {
        try
        {
            List<SearchPlan> plansLookedFor = [plan];
            var ring = await FindWithinLimitsAsync(plansLookedFor, fixedRadiusKm, secondLooks, ct);
            RecordExactModel(plansLookedFor, ring);
            return ring;
        }
        catch (TimeoutException tooBusy)
        {
            // Expected while the database is busy, and then for many searches: no stack trace.
            logger.LogWarning("Search refused, the database is too busy: {Reason}", tooBusy.Message);
            metrics.RecordRefused();
            return null;
        }
    }

    /// <summary>
    /// The looks as they are taken to be made. The listings, those within <paramref name="widestRadiusKm"/>, are asked
    /// only when the other looks found nothing: a caller that found something takes no further look.
    /// </summary>
    private static async IAsyncEnumerable<SearchLook> InOrderAsync(ISearchDocumentReader reader, SecondLooks looks,
        int widestRadiusKm, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var look in looks.OfCatalogWords) yield return look;
        if (looks.OfListedWords is not { } listed) yield break;
        if (listed.LookWith(await reader.FindOfferedWordsAsync(listed.AskedWords, widestRadiusKm, ct)) is { } lastLook)
            yield return lastLook;
    }

    /// <summary>
    /// Counts the search once, however often it looked, by the first of its looks that had a model to look up: the
    /// typed one, or one whose brand was corrected. A hit is a model in the answer, whichever look found it.
    /// </summary>
    private void RecordExactModel(IEnumerable<SearchPlan> plansLookedFor, SearchRing answer)
    {
        if (plansLookedFor.FirstOrDefault(plan => plan.HasModelSearch) is { } looked)
            metrics.RecordExactModel(answer.ExactModelCount > 0, looked.ModelPrefixes.Count);
    }

    /// <summary>
    /// Opens the one connection of a search and reads over it, each within its own time; the first look, then the
    /// second ones, whose plans are added to <paramref name="plansLookedFor"/>. A time that runs out is a
    /// <see cref="TimeoutException"/> for the caller.
    /// </summary>
    private async Task<SearchRing> FindWithinLimitsAsync(List<SearchPlan> plansLookedFor, int? fixedRadiusKm,
        SecondLooks secondLooks, CancellationToken ct)
    {
        var plan = plansLookedFor[0];
        await using var reader = await TimeLimit.RunAsync("Waiting for a database connection",
            options.ConnectionWaitMs, limit => store.OpenAsync(plan, limit), ct);
        return await TimeLimit.RunAsync("Reading the search documents", options.ReadTimeoutMs, async limit =>
        {
            var ring = await ReadRingAsync(reader, plan, fixedRadiusKm, limit);
            if (ring.Candidates.Count > 0 || ring.IsProbeFallback) return ring;
            return await LookAgainAsync(reader, secondLooks, plansLookedFor, fixedRadiusKm, limit, ct) ?? ring;
        }, ct);
    }

    /// <summary>
    /// The first ring of other words that holds something, or null when none does, a probe ran out of time (as after a
    /// first look: a wider ring may hold what this look asked for) or the search's time ran out. The first look ended
    /// in time, and its empty answer is true, so the search isn't refused. <paramref name="limit"/> ends with the
    /// search's time, or with <paramref name="ct"/>.
    /// </summary>
    private async Task<SearchRing?> LookAgainAsync(ISearchDocumentReader reader, SecondLooks looks,
        List<SearchPlan> plansLookedFor, int? fixedRadiusKm, CancellationToken limit, CancellationToken ct)
    {
        var hasLooked = false;
        try
        {
            await foreach (var look in InOrderAsync(reader, looks, WidestOf(fixedRadiusKm), limit))
            {
                hasLooked = true;
                plansLookedFor.Add(look.Plan);
                // Not disposed here: it reads over the connection of the reader it came from.
                var ring = await ReadRingAsync(reader.For(look.Plan), look.Plan, fixedRadiusKm, limit);
                if (ring.Candidates.Count > 0)
                {
                    metrics.RecordSecondLook(SearchMetrics.Hit);
                    return ring with { SecondLook = look };
                }
                if (ring.IsProbeFallback) break;
            }
            if (hasLooked) metrics.RecordSecondLook(SearchMetrics.Miss);
            return null;
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            logger.LogWarning("A search's second look ran out of time; answering that nothing was found");
            metrics.RecordSecondLook(SearchMetrics.Late);
            return null;
        }
    }

    /// <summary>The widest radius the search may use: the one asked for, or the ladder's last.</summary>
    private int WidestOf(int? fixedRadiusKm) => fixedRadiusKm ?? options.Expansion.Ladder[^1];

    /// <summary>
    /// 07 SR-4: the exact-model offers are read first, once, at the widest radius the search may use; every ring then
    /// takes its own from them. Their time counts against <see cref="SearchOptions.ReadTimeoutMs"/>, not the probe's.
    /// </summary>
    private async Task<SearchRing> ReadRingAsync(ISearchDocumentReader reader, SearchPlan plan, int? fixedRadiusKm,
        CancellationToken ct)
    {
        var models = plan.HasModelSearch
            ? new ExactModels(await reader.FindExactModelsAsync(WidestOf(fixedRadiusKm), ct),
                options)
            : ExactModels.None(options);
        return fixedRadiusKm is { } radiusKm
            ? await ReadAsync(reader, models, radiusKm, ct)
            : await ClimbLadderAsync(reader, plan, models, ct);
    }

    /// <summary>
    /// 07 SR-7: counting may take until <see cref="SearchOptions.ProbeTimeoutMs"/> after the search got its connection.
    /// Past that, the search answers with the widest ring it has read, or at
    /// <see cref="SearchExpansion.ProbeFallbackKm"/> if that is wider. It doesn't cut reading a ring short: the ring is
    /// the answer, or what the search falls back to.
    /// </summary>
    private async Task<SearchRing> ClimbLadderAsync(ISearchDocumentReader reader, SearchPlan plan, ExactModels models,
        CancellationToken ct)
    {
        var expansion = options.Expansion;
        using var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        probeTimeout.CancelAfter(options.ProbeTimeoutMs);
        var widestRead = new SearchRing(0, []);
        try
        {
            foreach (var radiusKm in expansion.Ladder.Where(radiusKm => IsReadAtOnce(plan, radiusKm)))
            {
                widestRead = await ReadAsync(reader, models, radiusKm, ct);
                if (await IsEnoughAsync(reader, plan, models, widestRead, probeTimeout.Token)) return widestRead;
            }

            var widerRadiiKm = expansion.Ladder.Where(radiusKm => radiusKm > widestRead.RadiusKm).ToList();
            if (widerRadiiKm.Count == 0) return widestRead;
            var counts = await CountAsync(reader, models, widerRadiiKm, probeTimeout.Token);
            return await ReadAsync(reader, models,
                counts.FirstOrDefault(expansion.IsEnough)?.RadiusKm ?? widerRadiiKm[^1], ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var fallbackKm = Math.Max(widestRead.RadiusKm, expansion.ProbeFallbackKm);
            // perf/lib/log-readers.sh counts "Search probe passed": a search perf run with too many fails.
            logger.LogWarning("Search probe passed {ProbeTimeoutMs} ms; searching at {RadiusKm} km",
                options.ProbeTimeoutMs, fallbackKm);
            metrics.RecordProbeFallback();
            var fallback = widestRead.RadiusKm == fallbackKm
                ? widestRead
                : await ReadAsync(reader, models, fallbackKm, ct);
            return fallback with { IsProbeFallback = true };
        }
    }

    /// <summary>
    /// A ring read through its location cells (DEC-024), whose count would read the same matches. For a query of only
    /// a place, the first ring: it is almost always enough, and one probe counts all the others nearest first.
    /// </summary>
    private bool IsReadAtOnce(SearchPlan plan, int radiusKm) => plan.IsPlaceBrowse
        ? radiusKm == options.Expansion.Ladder[0]
        : radiusKm <= options.Expansion.CellBoundMaxKm;

    private static async Task<SearchRing> ReadAsync(ISearchDocumentReader reader, ExactModels models, int radiusKm,
        CancellationToken ct) =>
        models.RingOf(radiusKm, await reader.FindCandidatesAsync(radiusKm, ct));

    /// <summary>
    /// 07 SR-2, from the candidates read. When they were cut, relevant ones may be missing (the cut takes offers first,
    /// or shops when those are asked for, whatever their match), so a ring that isn't enough by them is counted.
    /// </summary>
    private async Task<bool> IsEnoughAsync(ISearchDocumentReader reader, SearchPlan plan, ExactModels models,
        SearchRing ring, CancellationToken probeTimeout)
    {
        var expansion = options.Expansion;
        if (expansion.IsEnough(RingCount.Of(ring, expansion.MinRelevance, plan.ListsShops))) return true;
        if (!ring.IsTextCut) return false;
        return (await CountAsync(reader, models, [ring.RadiusKm], probeTimeout)).Any(expansion.IsEnough);
    }

    /// <summary>
    /// Doesn't start when the time is already used up. Each count is raised by its exact-model offers.
    /// </summary>
    private static async Task<IReadOnlyList<RingCount>> CountAsync(ISearchDocumentReader reader, ExactModels models,
        IReadOnlyList<int> radiiKm, CancellationToken probeTimeout)
    {
        probeTimeout.ThrowIfCancellationRequested();
        return (await reader.CountRingsAsync(radiiKm, probeTimeout)).Select(models.Raise).ToList();
    }
}
