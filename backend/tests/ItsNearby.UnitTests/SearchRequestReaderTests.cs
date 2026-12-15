using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The query string of <c>GET /v1/search</c> (ST-032; API-20.1, 01 §3.2 step 1, 01 §3.5): read into a search, or a
/// 400 that names the parameter and the rule, never the value.
/// </summary>
public sealed class SearchRequestReaderTests
{
    private const string LatLonRange = "lat must be between -90 and 90 and lon between -180 and 180.";
    private const string OnlyAvailable = "liveStatus must be AVAILABLE.";
    private const string PriceRange = "minPrice and maxPrice must be whole rupees from 0 to 10000000.";
    private const string QueryPlaceRule = "queryPlace must be OFF or a locality id.";

    private readonly SettableClock clock = new();
    private readonly SearchRequestReader reader;

    public SearchRequestReaderTests() => reader = new SearchRequestReader(Options(), Tokens(clock));

    [Fact]
    public void A_plain_query_gets_the_defaults()
    {
        var query = Read(new SearchParameters { Q = "  ceiling\u0000 fan\t ", Lat = 12.93, Lon = 77.62 });

        Assert.Equal(new SearchQuery
        {
            Q = "ceiling fan",
            Lat = 12.93,
            Lon = 77.62,
            AutoExpand = true,
            Lang = "en",
            Limit = 20,
            Sort = SearchSort.Relevance,
            Filters = query.Filters
        }, query);
        Assert.Equal(
            new SearchFilters { ResultKinds = query.Filters.ResultKinds, PriceTypes = query.Filters.PriceTypes },
            query.Filters);
        Assert.Empty(query.Filters.ResultKinds);
        Assert.Empty(query.Filters.PriceTypes);
    }

    [Fact]
    public void Every_parameter_is_read()
    {
        var parameters = new SearchParameters
        {
            Q = "fan",
            LocalityId = TestVocabulary.HsrLayout,
            RadiusKm = 2,
            AutoExpand = false,
            Lang = "kn",
            CategoryId = TestVocabulary.Fans,
            ResultKinds = ["POTENTIAL_SELLER,EXACT_OFFER", "EXACT_OFFER"],
            PriceType = ["STARTING_AT", "FIXED"],
            MinPrice = 500,
            MaxPrice = 5000,
            MinRating = 3.5,
            OpenNow = true,
            LiveStatus = "AVAILABLE",
            InStockOnly = true,
            VerifiedOnly = true,
            Sort = "PRICE_LOW",
            Cursor = "next",
            Limit = 50
        };

        var query = Read(parameters, isSignedIn: true);

        Assert.Equal(("fan", TestVocabulary.HsrLayout, 2, false, "kn"), (query.Q, query.LocalityId, query.RadiusKm,
            query.AutoExpand, query.Lang));
        Assert.Equal((SearchSort.PriceLow, "next", 50, true),
            (query.Sort, query.Cursor, query.Limit, query.IsSignedIn));
        // Lists in a stable order, so the same filters make the same cursor fingerprint.
        Assert.Equal([ResultKind.ExactOffer, ResultKind.PotentialSeller], query.Filters.ResultKinds);
        Assert.Equal(["FIXED", "STARTING_AT"], query.Filters.PriceTypes);
        Assert.Equal((TestVocabulary.Fans, 500m, 5000m, 3.5, true, true), (query.Filters.CategoryId,
            query.Filters.MinPrice, query.Filters.MaxPrice, query.Filters.MinRating, query.Filters.InStockOnly,
            query.Filters.VerifiedOnly));
        Assert.Equal((true, true), (query.Filters.OpenNow, query.Filters.LiveStatusAvailable));
    }

    [Fact]
    public void Without_the_two_filters_a_search_is_not_narrowed_by_hours_or_live_status() // 01 §3.5
    {
        var query = Read(new SearchParameters { Q = "fan", OpenNow = false });

        Assert.Equal((false, false), (query.Filters.OpenNow, query.Filters.LiveStatusAvailable));
    }

    [Fact]
    public void The_choice_about_the_words_place_is_read_only_with_words() // DEC-026 item 4
    {
        var whitefield = TestVocabulary.Whitefield.ToString();

        Assert.Equal(QueryPlaceChoice.Off, Read(new SearchParameters { Q = "fan", QueryPlace = "OFF" }).QueryPlace);
        Assert.Equal(QueryPlaceChoice.Offered(TestVocabulary.Whitefield),
            Read(new SearchParameters { Q = "fan", QueryPlace = whitefield.ToUpperInvariant() }).QueryPlace);
        Assert.Null(Read(new SearchParameters { CategoryId = TestVocabulary.Fans, QueryPlace = "OFF" }).QueryPlace);
        Assert.Null(Read(new SearchParameters { Q = "fan" }).QueryPlace);
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("kn", "kn")]
    [InlineData("fr", "en")]
    [InlineData(null, "en")]
    public void The_language_is_kannada_or_else_english(string? lang, string expected)
    {
        Assert.Equal(expected, Read(new SearchParameters { Q = "fan", Lang = lang }).Lang);
    }

    [Theory]
    [InlineData("RELEVANCE", SearchSort.Relevance)]
    [InlineData("DISTANCE", SearchSort.Distance)]
    [InlineData("PRICE_LOW", SearchSort.PriceLow)]
    public void Each_sort_is_read(string sort, SearchSort expected)
    {
        Assert.Equal(expected, Read(new SearchParameters { Q = "fan", Sort = sort }).Sort);
    }

    public static TheoryData<SearchParameters, string> InvalidRequests => new()
    {
        { new SearchParameters { Q = new string('a', 201) }, "q must be at most 200 characters." },
        {
            new SearchParameters { Q = "fan", SavedLocationId = Guid.CreateVersion7() },
            "savedLocationId is not supported yet: send lat and lon, or localityId."
        },
        { new SearchParameters { Q = "fan", QueryPlace = "off" }, QueryPlaceRule },
        { new SearchParameters { QueryPlace = "near" }, QueryPlaceRule }, // refused without words too
        { new SearchParameters { Q = "fan", Lat = 12.9 }, "lat and lon must be sent together." },
        { new SearchParameters { Q = "fan", Lon = 77.6 }, "lat and lon must be sent together." },
        {
            new SearchParameters { Q = "fan", Lat = 12.9, Lon = 77.6, LocalityId = Guid.CreateVersion7() },
            "Send either lat and lon or localityId, not both."
        },
        { new SearchParameters { Q = "fan", Lat = 91, Lon = 77.6 }, LatLonRange },
        { new SearchParameters { Q = "fan", Lat = -91, Lon = 77.6 }, LatLonRange },
        { new SearchParameters { Q = "fan", Lat = 12.9, Lon = 181 }, LatLonRange },
        { new SearchParameters { Q = "fan", Lat = 12.9, Lon = -181 }, LatLonRange },
        { new SearchParameters { Q = "fan", RadiusKm = 7 }, "radiusKm must be one of 1, 2, 5, 10, 20, 50." },
        // API-20.1: AVAILABLE is the only live status the filter takes (ST-040 slice 2).
        { new SearchParameters { Q = "fan", LiveStatus = "BUSY" }, OnlyAvailable },
        { new SearchParameters { Q = "fan", LiveStatus = "available" }, OnlyAvailable },
        { new SearchParameters { Q = "fan", LiveStatus = "" }, OnlyAvailable },
        {
            new SearchParameters { Q = "fan", ResultKinds = ["EXACT_OFFER,SPONSORED"] },
            "resultKinds must be EXACT_OFFER, PROVIDER or POTENTIAL_SELLER."
        },
        {
            new SearchParameters { Q = "fan", PriceType = ["free"] },
            "priceType must be FIXED, STARTING_AT, HOURLY or QUOTE."
        },
        { new SearchParameters { Q = "fan", MinPrice = -1 }, PriceRange },
        { new SearchParameters { Q = "fan", MaxPrice = 10_000_001 }, PriceRange },
        { new SearchParameters { Q = "fan", MinPrice = 99.5m }, PriceRange },
        {
            new SearchParameters { Q = "fan", MinPrice = 600, MaxPrice = 500 },
            "minPrice must not be more than maxPrice."
        },
        { new SearchParameters { Q = "fan", MinRating = 5.5 }, "minRating must be from 0 to 5." },
        { new SearchParameters { Q = "fan", MinRating = -1 }, "minRating must be from 0 to 5." },
        { new SearchParameters { Q = "fan", Sort = "rating" }, "sort must be RELEVANCE, DISTANCE or PRICE_LOW." },
        { new SearchParameters { Q = "fan", Limit = 0 }, "limit must be from 1 to 50." },
        { new SearchParameters { Q = "fan", Limit = 51 }, "limit must be from 1 to 50." }
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void An_invalid_request_is_a_400_naming_the_parameter_and_the_rule(SearchParameters parameters,
        string expectedMessage)
    {
        var result = reader.Read(parameters, isSignedIn: false);

        Assert.Equal(new Error(ErrorCodes.ValidationFailed, expectedMessage, 400), result.Error);
    }

    [Fact]
    public void Limits_at_the_edges_are_allowed()
    {
        Assert.Equal(1, Read(new SearchParameters { Q = "fan", Limit = 1 }).Limit);
        Assert.Equal(10_000_000m, Read(new SearchParameters { Q = "fan", MaxPrice = 10_000_000, MinPrice = 0 })
            .Filters.MaxPrice);
        Assert.Equal(200, Read(new SearchParameters { Q = new string('a', 200) }).Q.Length);
        Assert.Equal(-90, Read(new SearchParameters { Q = "fan", Lat = -90, Lon = 180 }).Lat);
    }

    [Fact]
    public void A_search_state_replays_its_search_for_whoever_asks_now()
    {
        // SRCH-06.1: every other parameter is ignored.
        var searched = new SearchQuery { Q = "plumber", LocalityId = TestVocabulary.Whitefield, Cursor = "page-2" };
        var stateId = reader.StateOf(searched with { IsSignedIn = true });

        var replayed = Read(new SearchParameters { SearchStateId = stateId, Q = "other", Limit = 0 },
            isSignedIn: false);

        Assert.Equal(SearchTestKit.Json(searched), SearchTestKit.Json(replayed));
        Assert.True(Read(new SearchParameters { SearchStateId = stateId }, isSignedIn: true).IsSignedIn);
    }

    [Fact]
    public void An_invalid_or_expired_search_state_is_an_invalid_cursor()
    {
        var stateId = reader.StateOf(new SearchQuery { Q = "plumber" });
        clock.UtcNow = Now.AddHours(1);

        var expired = reader.Read(new SearchParameters { SearchStateId = stateId }, isSignedIn: false);
        var garbage = reader.Read(new SearchParameters { SearchStateId = "garbage" }, isSignedIn: false);

        Assert.Equal((ErrorCodes.InvalidCursor, 400), (expired.Error!.Code, expired.Error.Status));
        Assert.Equal(ErrorCodes.InvalidCursor, garbage.Error!.Code);
    }

    private SearchQuery Read(SearchParameters parameters, bool isSignedIn = false)
    {
        var result = reader.Read(parameters, isSignedIn);
        Assert.Null(result.Error);
        return result.Value!;
    }
}
