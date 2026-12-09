using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// DEC-020 part 4 (ST-033): which searches the anonymous zero-result log counts, under which day, query, locality and
/// filters (item 7), and that counting never fails the search. Writing the count is covered by the integration tests.
/// </summary>
public sealed class ZeroResultLogTests
{
    private const string CountFailed = "Could not count a search that found nothing";

    /// <summary>
    /// Counting waits for the vocabulary inside the bound, and each test prepares a fresh vocabulary in the background:
    /// at 50 ms a slow CI runner timed out the preparation before the database was asked. Only the test about the bound
    /// uses a short bound, after preparing the vocabulary first, as a search has by the time it counts.
    /// </summary>
    private const int UnhurriedRecordTimeoutMs = 10_000;

    private const int ShortRecordTimeoutMs = 50;

    /// <summary>Mysuru: more than 5 km from every locality in the test vocabulary.</summary>
    private static readonly SearchPoint FarFromEveryLocality = new(12.2958, 76.6394);

    /// <summary>A value of each filter type that narrows a search.</summary>
    private static readonly IReadOnlyDictionary<Type, object> NarrowingValues = new Dictionary<Type, object>
    {
        [typeof(Guid?)] = Fans,
        [typeof(IReadOnlyList<ResultKind>)] = new[] { ResultKind.ExactOffer },
        [typeof(IReadOnlyList<string>)] = new[] { "FIXED" },
        [typeof(decimal?)] = 100m,
        [typeof(double?)] = 4.0,
        [typeof(bool)] = true
    };

    private readonly FakeDatabase database = new();
    private readonly MessageLogger<ZeroResultLog> logger = new();
    private readonly QueryVocabularyCache vocabularies =
        new(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance);

    [Theory]
    [InlineData("2026-12-07T18:29:59Z", "2026-12-07")]
    [InlineData("2026-12-07T18:30:00Z", "2026-12-08")]
    public void A_search_counts_on_its_day_in_India(string instant, string day)
    {
        // IST is UTC+05:30 all year: 18:30 UTC is midnight in Bengaluru.
        Assert.Equal(DateOnly.Parse(day), ZeroResultLog.IndianDayOf(DateTimeOffset.Parse(instant)));
    }

    [Theory]
    [InlineData("plumber 9845012345", "plumber #")]
    [InlineData("98450 12345", "#")]
    [InlineData("call 080-2345-6789 now", "call # now")]
    [InlineData("+91 98450.12345", "+#")]
    [InlineData("2 bhk 123456", "2 bhk 123456")]
    [InlineData("1.5 ton ac", "1.5 ton ac")]
    public void Runs_of_seven_or_more_digits_are_masked_so_no_phone_number_is_kept(string query, string kept)
    {
        Assert.Equal(kept, ZeroResultLog.Masked(query));
    }

    [Fact]
    public void A_query_longer_than_the_column_is_cut_between_whole_characters()
    {
        // 0023 keeps at most 200; normalising can lengthen a query ("ﬀ" unfolds to "ff").
        // "ಕೊ" is one character of 2 UTF-16 units, so the 200th unit falls inside the 100th "ಕೊ".
        var kannada = "a" + string.Concat(Enumerable.Repeat("ಕೊ", 110));

        var cut = ZeroResultLog.CutToStoredLength(kannada);

        Assert.Equal("short", ZeroResultLog.CutToStoredLength("short"));
        Assert.Equal("a" + string.Concat(Enumerable.Repeat("ಕೊ", 99)), cut);
    }

    [Fact]
    public void A_place_named_in_the_query_is_the_locality_counted()
    {
        // SRCH-03.1: the query's place replaces the one the client chose.
        var result = Nothing(Origin(Koramangala), place: Whitefield);

        Assert.Equal(Whitefield, Log().LocalityOf(new SearchQuery { LocalityId = HsrLayout }, result, Prepared));
    }

    [Fact]
    public void Without_one_the_locality_the_client_chose_is_counted()
    {
        Assert.Equal(HsrLayout,
            Log().LocalityOf(new SearchQuery { LocalityId = HsrLayout }, Nothing(Origin(Koramangala)), Prepared));
    }

    [Fact]
    public void A_device_origin_is_counted_in_the_locality_whose_centre_is_nearest()
    {
        // 300 m north-east of Koramangala's centre, about 3.6 km from HSR Layout's.
        var nearKoramangala = new SearchPoint(12.9372, 77.6265);

        Assert.Equal(Koramangala, Log().LocalityOf(new SearchQuery(), Nothing(nearKoramangala), Prepared));
    }

    [Fact]
    public void A_device_origin_farther_than_the_limit_from_every_locality_is_counted_in_none()
    {
        Assert.Null(Log().LocalityOf(new SearchQuery(), Nothing(FarFromEveryLocality), Prepared));
        Assert.Null(Log(maxLocalityDistanceKm: 0.1)
            .LocalityOf(new SearchQuery(), Nothing(new SearchPoint(12.9372, 77.6265)), Prepared));
    }

    [Fact]
    public void Two_localities_as_near_are_told_apart_by_id_so_the_count_always_lands_in_the_same_one()
    {
        // Binary-exact coordinates, so the two distances are equal to the last bit.
        VocabularyLocality[] twins =
        [
            new(Guid.Parse("00000000-0000-0000-0000-0000000000f2"), "East", null, [], 12.5, 77.53125, false, 0),
            new(Guid.Parse("00000000-0000-0000-0000-0000000000f1"), "West", null, [], 12.5, 77.46875, false, 0)
        ];
        var vocabulary = new QueryVocabulary(Source with { Localities = twins });

        Assert.Equal(twins[1].Id, Log().LocalityOf(new SearchQuery(), Nothing(new SearchPoint(12.5, 77.5)),
            vocabulary));
    }

    [Theory]
    [InlineData(12.93521, 77.62448, 0)]
    [InlineData(12.9116, 77.6474, 3.6)]
    [InlineData(13.0358, 77.597, 11.5)]
    public void The_distance_to_a_locality_is_the_straight_line_one_to_within_a_few_hundred_metres(
        double lat, double lon, double expectedKm)
    {
        var locality = new VocabularyLocality(Guid.Empty, "", null, [], lat, lon, false, 0);

        Assert.Equal(expectedKm, ZeroResultLog.ApproximateDistanceKm(SearchTestKit.Origin, locality), 0.2);
    }

    [Fact]
    public async Task Later_pages_replays_browses_and_searches_that_found_something_are_not_counted()
    {
        await RecordAsync(new SearchParameters { Q = "fan", Cursor = "next" }, "fan", Nothing(SearchTestKit.Origin));
        await RecordAsync(new SearchParameters { SearchStateId = "state" }, "fan", Nothing(SearchTestKit.Origin));
        await RecordAsync(new SearchParameters { CategoryId = Fans }, "", Nothing(SearchTestKit.Origin));
        await RecordAsync(new SearchParameters { Q = "fan" }, "fan", Nothing(SearchTestKit.Origin) with
        {
            Results =
            [
                new ResultCard
                {
                    ResultKind = "PROVIDER", Source = "FIRST_PARTY", BranchId = Guid.CreateVersion7(),
                    BusinessId = Guid.CreateVersion7(), LocationType = "STOREFRONT", Categories = [],
                    IsVerifiedProvider = false, ManagementStatus = SearchDocumentValues.Managed
                }
            ]
        });
        await RecordAsync(new SearchParameters { Q = "near me" }, "near me",
            Nothing(SearchTestKit.Origin, normalized: ""));

        Assert.Equal(0, database.Opened);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_search_narrowed_by_filters_or_a_radius_is_counted_with_their_names_only()
    {
        // DEC-020 item 7: "verified plumbers" or "something cheaper" that nobody offers tells ops whom to recruit or
        // verify. Names only: no price, category, radius or rating value is kept.
        var fan = new SearchQuery { Q = "fan" };
        (SearchQuery Query, string Name)[] narrowed =
        [
            (fan with { RadiusKm = 5 }, "RADIUS"),
            (fan with { AutoExpand = false }, "NO_AUTO_EXPAND"),
            (fan with { Filters = new SearchFilters { CategoryId = Fans } }, "CATEGORY"),
            (fan with { Filters = new SearchFilters { ResultKinds = [ResultKind.ExactOffer] } }, "RESULT_KINDS"),
            (fan with { Filters = new SearchFilters { PriceTypes = ["FIXED"] } }, "PRICE_TYPES"),
            (fan with { Filters = new SearchFilters { MinPrice = 100 } }, "MIN_PRICE"),
            (fan with { Filters = new SearchFilters { MaxPrice = 500 } }, "MAX_PRICE"),
            (fan with { Filters = new SearchFilters { MinRating = 4 } }, "MIN_RATING"),
            (fan with { Filters = new SearchFilters { InStockOnly = true } }, "IN_STOCK"),
            (fan with { Filters = new SearchFilters { VerifiedOnly = true } }, "VERIFIED")
        ];

        foreach (var (query, _) in narrowed)
            await Log().RecordAsync(new SearchParameters { Q = "fan" }, query, Nothing(SearchTestKit.Origin), default);

        Assert.Equal(narrowed.Length, database.Opened);
        Assert.All(narrowed, pair => Assert.Equal([pair.Name], ZeroResultLog.FiltersOf(pair.Query)));
    }

    [Fact]
    public void Filters_are_named_in_one_order_and_a_sort_narrows_nothing()
    {
        // One set of filters must make one row, whichever order the request listed them in.
        var fan = new SearchQuery { Q = "fan" };
        var narrowed = fan with
        {
            RadiusKm = 2,
            Filters = new SearchFilters { VerifiedOnly = true, MaxPrice = 500, CategoryId = Fans }
        };

        Assert.Equal(["RADIUS", "CATEGORY", "MAX_PRICE", "VERIFIED"], ZeroResultLog.FiltersOf(narrowed));
        Assert.Empty(ZeroResultLog.FiltersOf(fan with { Sort = SearchSort.Distance }));
    }

    [Fact]
    public void Every_filter_has_a_name_of_its_own()
    {
        // A filter added later (open now and live status come with ST-040) must be named in NarrowingFilters (and in
        // a migration's CHECK), or a search it empties would be counted as missing supply without it. A filter of a
        // new type fails here until it has a value.
        var names = typeof(SearchFilters).GetProperties().Select(filter =>
        {
            var filters = new SearchFilters();
            filter.SetValue(filters, NarrowingValues[filter.PropertyType]);
            return Assert.Single(ZeroResultLog.FiltersOf(new SearchQuery { Q = "fan", Filters = filters }));
        }).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public async Task A_failure_to_count_is_logged_and_the_search_stands()
    {
        database.Failure = new NpgsqlException("connection refused");

        await RecordAsync(new SearchParameters { Q = "fan" }, "fan", Nothing(SearchTestKit.Origin));

        Assert.Equal(1, database.Opened);
        Assert.Equal([CountFailed], logger.Messages);
    }

    [Fact]
    public async Task A_count_slower_than_the_timeout_is_abandoned_and_logged()
    {
        // NFR-01: counting must not slow the search.
        database.IsHanging = true;
        await vocabularies.GetAsync(CancellationToken.None);

        await Log(recordTimeoutMs: ShortRecordTimeoutMs).RecordAsync(
            new SearchParameters { Q = "fan" }, new SearchQuery { Q = "fan" }, Nothing(SearchTestKit.Origin),
            CancellationToken.None);

        Assert.Equal(1, database.Opened);
        Assert.Equal([CountFailed], logger.Messages);
    }

    [Fact]
    public async Task A_cancelled_request_stops()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        database.Failure = new OperationCanceledException(cancelled.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RecordAsync(new SearchParameters { Q = "fan" }, "fan", Nothing(SearchTestKit.Origin), cancelled.Token));
        Assert.Empty(logger.Messages);
    }

    private ZeroResultLog Log(double maxLocalityDistanceKm = 5, int recordTimeoutMs = UnhurriedRecordTimeoutMs)
    {
        var options = new SearchOptions { RecordTimeoutMs = recordTimeoutMs };
        options.ZeroResults.MaxLocalityDistanceKm = maxLocalityDistanceKm;
        return new ZeroResultLog(database, new UuidV7Generator(), new SettableClock(), vocabularies, options, logger);
    }

    private Task RecordAsync(SearchParameters parameters, string q, SearchResult result,
        CancellationToken ct = default) =>
        Log().RecordAsync(parameters, new SearchQuery { Q = q }, result, ct);

    private static SearchPoint Origin(Guid localityId)
    {
        var locality = Prepared.LocalitiesById[localityId];
        return new SearchPoint(locality.Lat, locality.Lon);
    }

    /// <summary>An answered page with no results, from <paramref name="origin"/>.</summary>
    private static SearchResult Nothing(SearchPoint origin, Guid? place = null, string normalized = "fan") => new(
        new QuerySummary(normalized, normalized, "en", "PRODUCT", 0.9,
            place is { } id ? new InterpretedPlace(id, "place", "QUERY_TEXT", 0.9) : null,
            null, null, null, false),
        new SearchLocation(origin, "DEVICE", 50, 5, true, "AUTO"),
        [], null, new SearchMeta("DISABLED", []), []);

    private sealed class FakeDatabase : IDbConnectionFactory
    {
        public int Opened { get; private set; }

        public Exception? Failure { get; set; }

        public bool IsHanging { get; set; }

        public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
        {
            Opened++;
            if (IsHanging) await Task.Delay(Timeout.Infinite, ct);
            throw Failure ?? new InvalidOperationException("Only failures are tested here.");
        }
    }

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(Source);
    }
}
