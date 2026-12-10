using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>A radius and its candidates, at most <see cref="SearchOptions.RankCandidateLimit"/>.</summary>
internal sealed record SearchRing(int RadiusKm, IReadOnlyList<SearchCandidate> Candidates);

/// <summary>
/// Settles a search's radius and reads its candidates (LOC-03, 01 §3.4, 07 SR-2), over one connection. DEC-025: a
/// narrow ring (<see cref="IsReadAtOnce"/>) is read at once and counted from the candidates read, so a search whose
/// first ring is enough, as most are, reads its matches once, not once to count them and again to rank them. Wider
/// rings are counted together first (the probe), and only the one that is enough is read.
/// </summary>
internal sealed class CandidateFinder(
    ISearchDocumentStore store, SearchOptions options, ILogger<CandidateFinder> logger)
{
    /// <summary>
    /// The candidates within <paramref name="fixedRadiusKm"/>, or without one in the first ring of the ladder that is
    /// enough (<see cref="SearchExpansion.IsEnough"/>), else in its last.
    /// </summary>
    public async Task<SearchRing> FindAsync(SearchPlan plan, int? fixedRadiusKm, CancellationToken ct)
    {
        await using var reader = await store.OpenAsync(plan, ct);
        return fixedRadiusKm is { } radiusKm
            ? await ReadAsync(reader, radiusKm, ct)
            : await ClimbLadderAsync(reader, plan, ct);
    }

    /// <summary>
    /// 07 SR-7: counting may take until <see cref="SearchOptions.ProbeTimeoutMs"/> after the search got its connection.
    /// Past that, the search answers with the widest ring it has read, or at
    /// <see cref="SearchExpansion.ProbeFallbackKm"/> if that is wider. Reading a ring isn't cut short: the ring is the
    /// answer, or what the search falls back to.
    /// </summary>
    private async Task<SearchRing> ClimbLadderAsync(ISearchDocumentReader reader, SearchPlan plan, CancellationToken ct)
    {
        var expansion = options.Expansion;
        using var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        probeTimeout.CancelAfter(options.ProbeTimeoutMs);
        var widestRead = new SearchRing(0, []);
        try
        {
            foreach (var radiusKm in expansion.Ladder.Where(radiusKm => IsReadAtOnce(plan, radiusKm)))
            {
                widestRead = await ReadAsync(reader, radiusKm, ct);
                if (await IsEnoughAsync(reader, widestRead, probeTimeout.Token)) return widestRead;
            }

            var widerRadiiKm = expansion.Ladder.Where(radiusKm => radiusKm > widestRead.RadiusKm).ToList();
            if (widerRadiiKm.Count == 0) return widestRead;
            var counts = await CountAsync(reader, widerRadiiKm, probeTimeout.Token);
            return await ReadAsync(reader, counts.FirstOrDefault(expansion.IsEnough)?.RadiusKm ?? widerRadiiKm[^1], ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var fallbackKm = Math.Max(widestRead.RadiusKm, expansion.ProbeFallbackKm);
            // perf/lib/log-readers.sh counts "Search probe passed": a search perf run with too many fails.
            logger.LogWarning("Search probe passed {ProbeTimeoutMs} ms; searching at {RadiusKm} km",
                options.ProbeTimeoutMs, fallbackKm);
            return widestRead.RadiusKm == fallbackKm ? widestRead : await ReadAsync(reader, fallbackKm, ct);
        }
    }

    /// <summary>
    /// A ring read through its location cells (DEC-024), whose count would read the same matches. For a query of only
    /// a place, the first ring: it is almost always enough, and one probe counts all the others nearest first.
    /// </summary>
    private bool IsReadAtOnce(SearchPlan plan, int radiusKm) => plan.IsPlaceBrowse
        ? radiusKm == options.Expansion.Ladder[0]
        : radiusKm <= options.Expansion.CellBoundMaxKm;

    private static async Task<SearchRing> ReadAsync(ISearchDocumentReader reader, int radiusKm, CancellationToken ct) =>
        new(radiusKm, await reader.FindCandidatesAsync(radiusKm, ct));

    /// <summary>
    /// 07 SR-2, from the candidates read. When they were cut, relevant ones may be missing (the cut takes offers first,
    /// whatever their match), so a ring that isn't enough by them is counted.
    /// </summary>
    private async Task<bool> IsEnoughAsync(ISearchDocumentReader reader, SearchRing ring,
        CancellationToken probeTimeout)
    {
        var expansion = options.Expansion;
        if (expansion.IsEnough(RingCount.Of(ring, expansion.MinRelevance))) return true;
        if (ring.Candidates.Count < options.RankCandidateLimit) return false;
        return (await CountAsync(reader, [ring.RadiusKm], probeTimeout)).Any(expansion.IsEnough);
    }

    /// <summary>Doesn't start when the time is already used up.</summary>
    private static Task<IReadOnlyList<RingCount>> CountAsync(ISearchDocumentReader reader, IReadOnlyList<int> radiiKm,
        CancellationToken probeTimeout)
    {
        probeTimeout.ThrowIfCancellationRequested();
        return reader.CountRingsAsync(radiiKm, probeTimeout);
    }
}
