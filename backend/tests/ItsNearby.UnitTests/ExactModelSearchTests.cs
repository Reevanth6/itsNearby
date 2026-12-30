using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// 07 SR-4, ST-060 design §23.14 items 5–8: the exact-model offers are read once a search at its widest radius; each
/// ring takes its own with its own distances, ahead of the text's candidates, and they count towards whether a ring is
/// enough (07 SR-2).
/// </summary>
public sealed class ExactModelSearchTests : IDisposable
{
    private readonly FakeDocumentStore store = new();
    private readonly MessageLogger<CandidateFinder> logger = new();
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    private static readonly SearchPlan Plan = new()
    {
        OriginLat = Origin.Lat,
        OriginLon = Origin.Lon,
        Keywords = [["havells"], ["hs1200"]],
        TypedKeywords = ["havells", "hs1200"],
        Categories = [],
        FilterCategoryIds = [],
        Filters = new SearchFilters(),
        StockWindows = new Dictionary<Guid, TimeSpan>(),
        DefaultStockWindow = TimeSpan.FromHours(72),
        Now = Now,
        ModelPrefixes = ["havells|hs1200|%"]
    };

    private static SearchCandidate ModelAt(double? storefrontKm, bool coversOrigin = false) =>
        Offer(distanceKm: null) with { StorefrontMeters = storefrontKm * 1000, CoversOrigin = coversOrigin };

    [Fact]
    public void A_ring_takes_the_offers_within_it_with_its_own_distance_and_the_identity_score()
    {
        // R2-1 (architect): a HYBRID offer whose area covers the origin has no distance in a ring its storefront is
        // outside, as CandidatesSql gives it.
        var near = ModelAt(3) with { MatchesTitle = false, MatchScore = 0 };
        var hybrid = ModelAt(30, coversOrigin: true);
        var serviceArea = ModelAt(null, coversOrigin: true);
        var far = ModelAt(7);
        var models = new ExactModels([near, hybrid, serviceArea, far], store.Options);

        var within = models.Within(5);

        Assert.Equal([near.Id, hybrid.Id, serviceArea.Id], within.Select(model => model.Id));
        Assert.Equal(new double?[] { 3, null, null }, within.Select(model => model.DistanceKm));
        Assert.All(within, model => Assert.Equal((store.Options.Match.Identity, true),
            (model.MatchScore, model.MatchesTitle)));
        Assert.Equal(new double?[] { 3, 30, null, 7 }, models.Within(50).Select(model => model.DistanceKm));
    }

    [Fact]
    public void The_exact_model_offers_come_first_and_a_document_found_both_ways_once()
    {
        var both = ModelAt(2);
        var models = new ExactModels([both, ModelAt(4)], store.Options);
        var text = new[] { Branch(distanceKm: 1), both with { DistanceKm = 2, MatchScore = 0.95 } };

        var ring = models.RingOf(5, text);

        Assert.Equal([both.Id, models.Within(5)[1].Id, text[0].Id], ring.Candidates.Select(candidate => candidate.Id));
        Assert.Equal(store.Options.Match.Identity, ring.Candidates[0].MatchScore);
        Assert.Equal((2, false), (ring.ExactModelCount, ring.IsTextCut));
    }

    [Fact]
    public void Only_the_texts_own_rows_say_whether_it_was_cut()
    {
        // R2-3 (architect, first round AR-3): 980 text rows and 30 exact-only rows were not cut; 1,000 text rows were.
        var models = new ExactModels([.. Enumerable.Range(0, 30).Select(_ => ModelAt(1))], store.Options);

        var notCut = models.RingOf(5, [.. Enumerable.Range(0, 980).Select(_ => Branch())]);
        var cut = ExactModels.None(store.Options).RingOf(5, [.. Enumerable.Range(0, 1000).Select(_ => Branch())]);

        Assert.Equal((1010, false), (notCut.Candidates.Count, notCut.IsTextCut));
        Assert.True(cut.IsTextCut);
    }

    [Fact]
    public void A_counted_ring_is_raised_to_at_least_its_exact_model_offers_capped_as_the_probe_caps()
    {
        var models = new ExactModels([.. Enumerable.Range(0, 12).Select(_ => ModelAt(15)), ModelAt(40)],
            store.Options);

        Assert.Equal(new RingCount(20, 10, 3), models.Raise(new RingCount(20, 1, 0)));
        Assert.Equal(new RingCount(10, 4, 1), models.Raise(new RingCount(10, 4, 1)));
        Assert.Equal(new RingCount(50, 10, 3), models.Raise(new RingCount(50, 10, 3)));
    }

    [Fact]
    public void Exact_model_offers_below_the_relevance_threshold_raise_nothing()
    {
        store.Options.Expansion.MinRelevance = 1;
        store.Options.Match.Identity = 0.99;
        store.Options.Match.Title = 0.9;
        var models = new ExactModels([ModelAt(1)], store.Options);

        Assert.Equal(new RingCount(20, 0, 0), models.Raise(new RingCount(20, 0, 0)));
    }

    [Fact]
    public async Task The_offers_are_read_once_at_the_widest_ring_and_a_near_model_stops_the_climb()
    {
        // SR-7, AR-4: three offers of the model only this path finds, 4 km away: the first ring is enough.
        store.ExactModelDocuments = [ModelAt(4), ModelAt(4), ModelAt(4)];
        store.Documents = [.. Enumerable.Range(0, 10).Select(_ => Branch(distanceKm: 30))];

        var ring = await FindAsync(Plan);

        Assert.Equal((5, 3), (ring.RadiusKm, ring.ExactModelCount));
        Assert.Equal([50], store.ExactModelRadiiKm);
        Assert.Equal([5], store.ReadRadiiKm);
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Hit), (SearchMetrics.KeysTag, "1")));
    }

    [Fact]
    public async Task A_counted_ring_with_enough_exact_model_offers_is_the_answer()
    {
        // The text finds nothing near; the probe counts 20 and 50 km, and the model's offers at 15 km make 20 enough.
        store.ExactModelDocuments = [ModelAt(15), ModelAt(15), ModelAt(15)];

        var ring = await FindAsync(Plan);

        Assert.Equal((20, 3), (ring.RadiusKm, ring.ExactModelCount));
        Assert.Equal(["20,50"], store.CountedRadiiKm);
        Assert.Equal([5, 10, 20], store.ReadRadiiKm);
    }

    [Fact]
    public async Task A_fixed_radius_reads_the_offers_at_that_radius_and_a_miss_is_counted()
    {
        store.ExactModelDocuments = [ModelAt(4)];

        var ring = await FindAsync(Plan with { ModelPrefixes = ["a|1|%", "b|2|%", "c|3|%"] }, fixedRadiusKm: 2);

        Assert.Equal((2, 0), (ring.RadiusKm, ring.ExactModelCount));
        Assert.Equal([2], store.ExactModelRadiiKm);
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Miss), (SearchMetrics.KeysTag, "3_or_more")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_a_model_or_with_no_offers_shown_the_path_does_not_run(bool hasModel)
    {
        store.ExactModelDocuments = [ModelAt(1)];
        var plan = hasModel
            ? Plan with { Filters = new SearchFilters { ResultKinds = [ResultKind.Provider] } }
            : Plan with { ModelPrefixes = [] };

        var ring = await FindAsync(plan);

        Assert.Equal(0, ring.ExactModelCount);
        Assert.Empty(store.ExactModelRadiiKm);
        Assert.Equal(0, metrics.Sum(SearchMetrics.ExactModels));
    }

    [Theory]
    [InlineData(true)]  // both looks look the model up
    [InlineData(false)] // only the first does
    public async Task A_search_that_looks_again_is_counted_once_by_the_model_typed(bool isModelInSecondLook)
    {
        // DEC-110: nothing found for the typed words, and a shop for the other ones.
        store.SecondLookDocuments["havells hs1200"] = [Branch(distanceKm: 3)];
        var other = isModelInSecondLook ? Plan : Plan with { ModelPrefixes = [] };

        var ring = await FindAsync(Plan with { ModelPrefixes = ["a|1|%", "b|2|%"] }, secondPlan: other);

        Assert.Single(ring.Candidates);
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels));
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Miss), (SearchMetrics.KeysTag, "2")));
    }

    [Theory]
    [InlineData(1, SearchMetrics.Hit)]
    [InlineData(0, SearchMetrics.Miss)]
    public async Task A_model_only_the_second_look_could_look_up_is_counted_whether_it_is_found_or_not(int offerCount,
        string expectedOutcome)
    {
        // "havels hs1200": without its brand there is no key to look up.
        store.ExactModelDocuments = [.. Enumerable.Range(0, offerCount).Select(_ => ModelAt(4))];

        var ring = await FindAsync(Plan with { ModelPrefixes = [] }, secondPlan: Plan);

        Assert.Equal(offerCount, ring.ExactModelCount);
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels));
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, expectedOutcome), (SearchMetrics.KeysTag, "1")));
    }

    [Fact]
    public async Task A_model_the_second_look_finds_is_a_hit_of_the_one_typed()
    {
        // The typed key names another model; the offers are read again with the corrected one.
        store.SecondLookExactModelDocuments = [ModelAt(4)];

        var ring = await FindAsync(Plan with { ModelPrefixes = ["a|1|%", "b|2|%"] }, secondPlan: Plan);

        Assert.Equal(1, ring.ExactModelCount);
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels));
        Assert.Equal(1, metrics.Sum(SearchMetrics.ExactModels,
            (SearchMetrics.OutcomeTag, SearchMetrics.Hit), (SearchMetrics.KeysTag, "2")));
    }

    private async Task<SearchRing> FindAsync(SearchPlan plan, int? fixedRadiusKm = null, SearchPlan? secondPlan = null)
    {
        var secondLooks = secondPlan is null ? NoSecondLook : new SecondLooks([new SearchLook(Words: null, secondPlan)]);
        var ring = await new CandidateFinder(store, store.Options, new SearchMetrics(metrics.Factory), logger)
            .FindAsync(plan, fixedRadiusKm, secondLooks, CancellationToken.None);
        Assert.NotNull(ring);
        return ring;
    }
}
