using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The home's "Nearby" (API-20.5, ENG-01, SCR-MC-03; ST-119, DEC-104 item 4) as a search: verified businesses around
/// the origin, within a radius that never widens, and with neither words nor a category.
/// </summary>
public sealed class HomeNearbyTests
{
    private static readonly HomeParameters FromTheDevice = new() { Lat = Origin.Lat, Lon = Origin.Lon };

    private readonly FakeDocumentStore store = new();
    private readonly FakeConnections connections = new();

    [Fact]
    public void It_asks_for_verified_businesses_within_its_own_radius_and_number()
    {
        var query = Reader(Options(change => (change.Nearby.MaxItems, change.Nearby.RadiusKm) = (4, 7)))
            .ReadNearby(new HomeParameters { LocalityId = TestVocabulary.HsrLayout, Lang = "kn" }).Value!;

        Assert.True(query.IsNearby);
        Assert.Equal(
            (TestVocabulary.HsrLayout, "kn", 4, 7),
            (query.LocalityId, query.Lang, query.Limit, query.RadiusKm));
        Assert.False(query.AutoExpand);
        Assert.True(query.Filters.VerifiedOnly);
        Assert.Equal([ResultKind.Provider], query.Filters.ResultKinds);
        Assert.Equal(("", null), (query.Q, query.Filters.CategoryId));
    }

    public static TheoryData<HomeParameters, string> UnusableRequests => new()
    {
        { new HomeParameters { Lat = 12.93 }, "lat and lon must be sent together." },
        {
            new HomeParameters { Lat = 12.93, Lon = 77.62, LocalityId = TestVocabulary.HsrLayout },
            "Send either lat and lon or localityId, not both."
        },
        {
            new HomeParameters { Lat = 91, Lon = 77.62 },
            "lat must be between -90 and 90 and lon between -180 and 180."
        }
    };

    [Theory]
    [MemberData(nameof(UnusableRequests), DisableDiscoveryEnumeration = true)]
    public void A_place_that_cannot_be_read_is_refused_as_a_search_refuses_it(HomeParameters parameters,
        string expected)
    {
        var request = Reader(Options()).ReadNearby(parameters);

        Assert.Equal((ErrorCodes.ValidationFailed, expected), (request.Error!.Code, request.Error.Message));
    }

    [Fact]
    public async Task It_is_answered_without_words_or_a_category_and_never_looks_further_than_its_radius()
    {
        store.Documents = [Branch(distanceKm: 3), Branch(distanceKm: 12)];

        var page = (await NearbyAsync(FromTheDevice)).Result!;

        Assert.Equal([10], store.ReadRadiiKm);
        var card = Assert.Single(page.Results);
        Assert.Equal((store.Documents[0].BranchId, "PROVIDER"), (card.BranchId, card.ResultKind));
        Assert.Null(page.Query.InterpretedCategory);
        Assert.Equal((10, "MANUAL", false),
            (page.Location.RadiusKm, page.Location.RadiusMode, page.Location.AutoExpanded));
        Assert.Equal((true, true), (store.LastPlan!.IsBrowse, store.LastPlan.Filters.VerifiedOnly));
    }

    [Fact]
    public async Task It_shows_no_more_than_its_number()
    {
        store.Documents = [.. Enumerable.Range(1, 5).Select(km => Branch(distanceKm: km))];

        var page = (await NearbyAsync(FromTheDevice, change => change.Nearby.MaxItems = 2)).Result!;

        Assert.Equal(2, page.Results.Count);
    }

    [Fact]
    public async Task It_starts_from_the_chosen_area()
    {
        await NearbyAsync(new HomeParameters { LocalityId = TestVocabulary.Whitefield });

        Assert.Equal((12.9698, 77.75), (store.LastPlan!.OriginLat, store.LastPlan.OriginLon));
    }

    [Fact]
    public async Task It_needs_a_place_that_is_known()
    {
        var nowhere = await NearbyAsync(new HomeParameters());
        var unknown = await NearbyAsync(new HomeParameters { LocalityId = Guid.CreateVersion7() });

        Assert.Equal(400, nowhere.Error!.Status);
        Assert.StartsWith("lat and lon, or localityId", nowhere.Error.Message);
        Assert.Equal((400, "localityId is not a known locality."), (unknown.Error!.Status, unknown.Error.Message));
    }

    [Fact]
    public async Task It_leaves_no_interpretation_sample()
    {
        await NearbyAsync(FromTheDevice);

        Assert.Equal(0, connections.OpenCount);
    }

    private static SearchRequestReader Reader(SearchOptions options) => new(options, Tokens(options: options));

    private Task<SearchOutcome> NearbyAsync(HomeParameters parameters, Action<SearchOptions>? change = null)
    {
        var options = Options(change);
        return Service(options).SearchAsync(Reader(options).ReadNearby(parameters).Value!,
            Task.FromResult<Guid?>(null), CancellationToken.None);
    }

    /// <summary>Every search that may be sampled is, so a trace of the home's would show.</summary>
    private SearchService Service(SearchOptions options)
    {
        store.Options = options;
        var clock = new SettableClock();
        var metrics = new SearchMetrics(TestMeters.Factory);
        var interpretationLog = new QueryInterpretationLog(new BestEffortWriter(connections, options, metrics),
            new UuidV7Generator(), options, NullLogger<QueryInterpretationLog>.Instance)
        {
            NextSample = () => 0
        };
        var collaborators = new SearchCollaborators(options, Tokens(clock, options), new SearchRanker(options),
            new SearchResults(options, new TestFlags()), interpretationLog, clock, new TestBranchCards(),
            new TestOfferCardPrices(), new TestRentalCards(), new TestSeriousReports());
        return new SearchService(
            new QueryVocabularyCache(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance),
            new QueryReader(new SearchQueryOptions(), metrics, NullLogger<QueryReader>.Instance),
            new CandidateFinder(store, options, metrics, NullLogger<CandidateFinder>.Instance), collaborators);
    }

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(TestVocabulary.Source);
    }
}
