using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// Search documents in memory, read as the Postgres store reads them (07 SR-2): a ring holds the documents within its
/// radius and those whose service area covers the origin, its candidates are cut with offers first, then the best
/// match, then the nearest, and its counts of relevant documents are capped. When shops are asked for they come first,
/// and only they count (DEC-110). Keeps which rings were read and counted.
/// </summary>
internal sealed class FakeDocumentStore : ISearchDocumentStore
{
    public List<SearchCandidate> Documents { get; set; } = [];

    /// <summary>
    /// What a second look finds, by the words it searches ("carpenter"); none for other words. A search's first look
    /// always finds <see cref="Documents"/>.
    /// </summary>
    public Dictionary<string, List<SearchCandidate>> SecondLookDocuments { get; } = [];

    /// <summary>The words offers are named with (BUG-084).</summary>
    public HashSet<string> OfferedWords { get; } = [];

    /// <summary>The words of each question which of them offers are named with.</summary>
    public List<string> AskedWords { get; } = [];

    /// <summary>How far each question looked.</summary>
    public List<int> AskedRadiiKm { get; } = [];

    /// <summary>Runs inside that question, with its own cancellation.</summary>
    public Func<CancellationToken, Task>? HoldQuestion { get; set; }

    /// <summary>The plans of the second looks.</summary>
    public List<SearchPlan> SecondLookPlans { get; } = [];

    /// <summary>
    /// What the exact-model path finds, at any distance: each with <see cref="SearchCandidate.StorefrontMeters"/> or
    /// <see cref="SearchCandidate.CoversOrigin"/>, read nearest first within the radius as the Postgres store reads it.
    /// </summary>
    public List<SearchCandidate> ExactModelDocuments { get; set; } = [];

    /// <summary>What it finds for a second look; null for the same as <see cref="ExactModelDocuments"/>.</summary>
    public List<SearchCandidate>? SecondLookExactModelDocuments { get; set; }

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
        return new Reader(this, plan, Documents);
    }

    private static IEnumerable<SearchCandidate> Within(List<SearchCandidate> documents, int radiusKm) =>
        documents.Where(document => document.DistanceKm <= radiusKm || document.CoversOrigin);

    private sealed class Reader(FakeDocumentStore store, SearchPlan plan, List<SearchCandidate> documents)
        : ISearchDocumentReader
    {
        public ISearchDocumentReader For(SearchPlan otherPlan)
        {
            store.SecondLookPlans.Add(otherPlan);
            return new Reader(store, otherPlan,
                store.SecondLookDocuments.GetValueOrDefault(string.Join(' ', otherPlan.TypedKeywords), []));
        }

        public async Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(int radiusKm, CancellationToken ct)
        {
            store.ReadRadiiKm.Add(radiusKm);
            if (store.HoldRead is { } hold) await hold(radiusKm, ct);
            return Within(documents, radiusKm)
                .OrderByDescending(document => document.DocKind == DocKinds.Offer != plan.ListsShops)
                .ThenByDescending(document => plan.ListsShops && document.DistanceKm is not null)
                .ThenByDescending(document => document.MatchScore).ThenBy(document => document.DistanceKm ?? 0)
                .Take(store.Options.RankCandidateLimit).ToList();
        }

        public Task<IReadOnlyList<SearchCandidate>> FindExactModelsAsync(int radiusKm, CancellationToken ct)
        {
            store.ExactModelRadiiKm.Add(radiusKm);
            var isSecondLook = store.SecondLookPlans.Contains(plan);
            var documentsOfModels = isSecondLook ? store.SecondLookExactModelDocuments : null;
            IReadOnlyList<SearchCandidate> models = (documentsOfModels ?? store.ExactModelDocuments)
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
            return radiiKm.Select(CountOf).ToList();
        }

        public async Task<IReadOnlySet<string>> FindOfferedWordsAsync(IReadOnlyList<string> words, int radiusKm,
            CancellationToken ct)
        {
            store.AskedWords.Add(string.Join(' ', words));
            store.AskedRadiiKm.Add(radiusKm);
            if (store.HoldQuestion is { } hold) await hold(ct);
            return words.Where(store.OfferedWords.Contains).ToHashSet();
        }

        private RingCount CountOf(int radiusKm)
        {
            var expansion = store.Options.Expansion;
            var relevant = Within(documents, radiusKm)
                .Where(document => document.MatchScore >= expansion.MinRelevance)
                .Where(document => !plan.ListsShops || document.DocKind != DocKinds.Offer).ToList();
            var wanted = relevant.Count(document => plan.ListsShops
                ? document.DistanceKm <= radiusKm
                : document.DocKind == DocKinds.Offer);
            return new RingCount(radiusKm, Math.Min(relevant.Count, expansion.MinCount),
                Math.Min(wanted, expansion.MinExact));
        }

        public ValueTask DisposeAsync()
        {
            store.DisposedCount++;
            return ValueTask.CompletedTask;
        }
    }
}
