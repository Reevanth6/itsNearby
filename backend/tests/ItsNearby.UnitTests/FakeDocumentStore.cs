using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// Search documents in memory, read as the Postgres store reads them (07 SR-2): a ring holds the documents within its
/// radius and those whose service area covers the origin, its candidates are cut with offers first, then the best
/// match, then the nearest, and its counts of relevant documents are capped. Keeps which rings were read and counted.
/// </summary>
internal sealed class FakeDocumentStore : ISearchDocumentStore
{
    public List<SearchCandidate> Documents { get; set; } = [];

    /// <summary>
    /// What the exact-model path finds, at any distance: each with <see cref="SearchCandidate.StorefrontMeters"/> or
    /// <see cref="SearchCandidate.CoversOrigin"/>, read nearest first within the radius as the Postgres store reads it.
    /// </summary>
    public List<SearchCandidate> ExactModelDocuments { get; set; } = [];

    /// <summary>The radius of each exact-model read.</summary>
    public List<int> ExactModelRadiiKm { get; } = [];

    /// <summary>The service's settings, for the cut and the caps.</summary>
    public SearchOptions Options { get; set; } = new();

    /// <summary>Runs while a search waits for its connection, with the wait's own cancellation.</summary>
    public Func<CancellationToken, Task>? HoldOpen { get; set; }

    /// <summary>Runs inside each read of candidates, with the radius read and the read's own cancellation.</summary>
    public Func<int, CancellationToken, Task>? HoldRead { get; set; }

    /// <summary>Runs inside each count, with the count's own cancellation.</summary>
    public Func<CancellationToken, Task>? HoldCount { get; set; }

    public SearchPlan? LastPlan { get; private set; }

    public List<int> ReadRadiiKm { get; } = [];

    /// <summary>The rings of each count, as "20,50".</summary>
    public List<string> CountedRadiiKm { get; } = [];

    public int OpenedCount { get; private set; }

    public int DisposedCount { get; private set; }

    public async Task<ISearchDocumentReader> OpenAsync(SearchPlan plan, CancellationToken ct)
    {
        if (HoldOpen is { } hold) await hold(ct);
        LastPlan = plan;
        OpenedCount++;
        return new Reader(this);
    }

    private IEnumerable<SearchCandidate> Within(int radiusKm) =>
        Documents.Where(document => document.DistanceKm <= radiusKm || document.CoversOrigin);

    private RingCount CountOf(int radiusKm)
    {
        var expansion = Options.Expansion;
        var relevant = Within(radiusKm).Where(document => document.MatchScore >= expansion.MinRelevance).ToList();
        return new RingCount(radiusKm, Math.Min(relevant.Count, expansion.MinCount),
            Math.Min(relevant.Count(document => document.DocKind == DocKinds.Offer), expansion.MinExact));
    }

    private sealed class Reader(FakeDocumentStore store) : ISearchDocumentReader
    {
        public async Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(int radiusKm, CancellationToken ct)
        {
            store.ReadRadiiKm.Add(radiusKm);
            if (store.HoldRead is { } hold) await hold(radiusKm, ct);
            return store.Within(radiusKm).OrderByDescending(document => document.DocKind == DocKinds.Offer)
                .ThenByDescending(document => document.MatchScore).ThenBy(document => document.DistanceKm ?? 0)
                .Take(store.Options.RankCandidateLimit).ToList();
        }

        public Task<IReadOnlyList<SearchCandidate>> FindExactModelsAsync(int radiusKm, CancellationToken ct)
        {
            store.ExactModelRadiiKm.Add(radiusKm);
            IReadOnlyList<SearchCandidate> models = store.ExactModelDocuments
                .Where(model => model.CoversOrigin || model.StorefrontMeters <= radiusKm * 1000.0)
                .OrderBy(model => model.CoversOrigin ? 0 : model.StorefrontMeters)
                .Take(store.Options.ModelCandidateLimit)
                .ToList();
            return Task.FromResult(models);
        }

        public async Task<IReadOnlyList<RingCount>> CountRingsAsync(IReadOnlyList<int> radiiKm, CancellationToken ct)
        {
            store.CountedRadiiKm.Add(string.Join(',', radiiKm));
            if (store.HoldCount is { } hold) await hold(ct);
            return radiiKm.Select(store.CountOf).ToList();
        }

        public ValueTask DisposeAsync()
        {
            store.DisposedCount++;
            return ValueTask.CompletedTask;
        }
    }
}
