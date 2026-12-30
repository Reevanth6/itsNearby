using System.Net;
using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-032 filters and sorts (01 §3.5, API-20.1) in the search SQL, and the sampled interpretation log with its
/// retention (03 §3.13) and the API's readiness (ARC-09.3).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchFilterTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly SearchDocumentFacts cheapInStock = OfferAt(3) with
    {
        PriceType = "FIXED",
        PriceAmount = 500,
        PriceConfirmedAt = Now.AddDays(-1),
        StockStatus = "IN_STOCK",
        StockConfirmedAt = Now.AddHours(-5),
        IsVerifiedProvider = true,
        RatingAvg = 4.5m,
        ReviewCount = 8
    };

    private readonly SearchDocumentFacts dearOutOfStock = OfferAt(1) with
    {
        PriceType = "FIXED",
        PriceAmount = 2000,
        StockStatus = "OUT_OF_STOCK",
        StockConfirmedAt = Now.AddHours(-1),
        RatingAvg = 3.9m,
        ReviewCount = 2
    };

    private readonly SearchDocumentFacts quoted = OfferAt(2) with { PriceType = "QUOTE" };

    /// <summary>In stock, but confirmed 4 days ago: past the day its stock is fresh.</summary>
    private readonly SearchDocumentFacts staleInStock = OfferAt(4) with
    {
        PriceType = "STARTING_AT",
        PriceAmount = 800,
        StockStatus = "IN_STOCK",
        StockConfirmedAt = Now.AddDays(-4)
    };

    [Theory]
    [InlineData("&priceType=QUOTE", "quoted")]
    [InlineData("&priceType=FIXED,STARTING_AT&minPrice=600", "dearOutOfStock,staleInStock")]
    [InlineData("&minPrice=600&maxPrice=1000", "staleInStock")]
    [InlineData("&maxPrice=1000", "cheapInStock,staleInStock")]
    [InlineData("&inStockOnly=true", "cheapInStock")]
    [InlineData("&verifiedOnly=true", "cheapInStock")]
    [InlineData("&minRating=4", "cheapInStock")]
    [InlineData("&resultKinds=PROVIDER", "")]
    public async Task Filters_keep_only_what_matches_them(string filters, string expectedNames)
    {
        await SeedFourOffersAsync();
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", filters));

        Assert.Equal(IdsNamed(expectedNames).Order(), IdsOf(response).Order());
    }

    [Theory]
    [InlineData("DISTANCE", "dearOutOfStock,quoted,cheapInStock,staleInStock")]
    [InlineData("PRICE_LOW", "cheapInStock,staleInStock,dearOutOfStock,quoted")]
    public async Task Sorts_order_the_offers(string sort, string expectedNames)
    {
        await SeedFourOffersAsync();
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", $"&sort={sort}"));

        Assert.Equal(IdsNamed(expectedNames), IdsOf(response));
    }

    [Fact]
    public async Task The_in_stock_filter_uses_the_strictest_window_of_the_document_categories()
    {
        // 01 §5.4: a category may have a window of its own, here half the default day.
        await using var window = await OwnWindow.OfAsync(Database, Kirana, "STOCK", TimeSpan.FromHours(12));
        var rice = OfferAt(1, "India Gate basmati rice", Kirana) with
        {
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddHours(-20)
        };
        await SeedAsync([rice]);
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = await SearchAsync(client, Near("basmati rice"));
        var inStock = await SearchAsync(client, Near("basmati rice", "&inStockOnly=true"));

        Assert.Equal([rice.Id], IdsOf(unfiltered));
        Assert.Equal("AGING", ResultsOf(unfiltered)[0].GetProperty("stock").GetProperty("freshness").GetString());
        Assert.Empty(ResultsOf(inStock));
    }

    [Fact]
    public async Task The_in_stock_filter_and_the_freshness_rule_agree_at_the_window_s_exact_end()
    {
        // ST-060 A-14, B-6: SearchSql.PassesFilters states FRESH in SQL; OfferFreshness (Taxonomy.Contracts) states
        // it in C#. At the end of the stock window of fans, to the microsecond Postgres keeps, both say the same.
        var clock = new TestClock();
        if (clock.UtcNow.Ticks % TimeSpan.TicksPerMicrosecond is var spare and > 0)
            clock.Advance(TimeSpan.FromTicks(TimeSpan.TicksPerMicrosecond - spare));
        var window = TimeSpan.FromDays(1);
        var atTheEnd = OfferAt(1) with
        {
            StockStatus = "IN_STOCK",
            StockConfirmedAt = clock.UtcNow - window
        };
        var justPast = OfferAt(2) with
        {
            StockStatus = "IN_STOCK",
            StockConfirmedAt = clock.UtcNow - window - TimeSpan.FromMicroseconds(1)
        };
        await SeedAsync([atTheEnd, justPast]);
        await using var api = new DatabaseApiFactory(Database.ConnectionString, UnhurriedSearch.Settings(),
            new TestHostOverrides(Clock: clock));

        var inStock = IdsOf(await SearchAsync(api.CreateClient(), Near("ceiling fan", "&inStockOnly=true")));
        var fresh = new[] { atTheEnd, justPast }.Where(offer => OfferFreshness.StateOf(
            new FreshnessFact(offer.StockConfirmedAt, window, true), clock.UtcNow) == OfferFreshnessState.Fresh)
            .Select(offer => offer.Id);

        Assert.Equal([atTheEnd.Id], inStock);
        Assert.Equal(inStock, fresh);
    }

    [Fact]
    public async Task The_in_stock_filter_keeps_exactly_the_offers_whose_availability_is_confirmed()
    {
        // 01 §4, §3.8 (architect review): an unmanaged listing's stock claims are suppressed, so it is never in stock;
        // an offer with no category is judged by the default window, as its card is.
        var unmanaged = OfferAt(1) with
        {
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddHours(-1),
            ManagementStatus = "UNMANAGED"
        };
        var uncategorised = OfferAt(2) with
        {
            CategoryIds = [],
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddHours(-1)
        };
        await SeedAsync([unmanaged, uncategorised]);
        await using var api = Api();
        var client = api.CreateClient();

        var unfiltered = ResultsOf(await SearchAsync(client, Near("ceiling fan")));
        var inStock = await SearchAsync(client, Near("ceiling fan", "&inStockOnly=true"));

        var availability = unfiltered.ToDictionary(card => card.GetProperty("offerId").GetGuid(),
            card => card.GetProperty("availabilityConfirmed").GetBoolean());
        Assert.Equal(new Dictionary<Guid, bool> { [unmanaged.Id] = false, [uncategorised.Id] = true }, availability);
        Assert.Equal([uncategorised.Id], IdsOf(inStock));
    }

    [Fact]
    public async Task Only_the_best_candidates_are_ranked_and_a_covering_service_area_counts_as_0_km()
    {
        // 07 SR-2 step 3 (architect review): the candidate cut orders as ranking does, offers first, so a pro whose
        // area covers you is not cut behind storefronts that match equally well.
        var offer = OfferAt(4, "Havells ceiling fan");
        var nearShop = BranchAt(1, "Havells ceiling fan", Fans);
        var coveringPro = BranchAt(0, "Havells ceiling fan", Fans) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(Origin, sideKm: 6)
        };
        await SeedAsync([offer], [nearShop, coveringPro]);
        await using var api = Api(("Search:RankCandidateLimit", "2"), ("Search:Paging:SignedInMaxResults", "2"),
            ("Search:Paging:GuestMaxResults", "2"), ("Search:Paging:DefaultLimit", "2"),
            ("Search:Paging:MaxLimit", "2"));

        var results = ResultsOf(await SearchAsync(api.CreateClient(), Near("havells ceiling fan")));

        Assert.Equal(["EXACT_OFFER", "PROVIDER"], results.Select(card => card.GetProperty("resultKind").GetString()));
        Assert.Equal(coveringPro.Id, results[1].GetProperty("branchId").GetGuid());
    }

    [Fact]
    public async Task A_sampled_search_keeps_what_it_understood_without_who_asked_and_goes_after_30_days()
    {
        // 03 §3.13: no user, session or origin; 30 days, purged by the worker's hourly job (ARC-04.8).
        await SeedAsync([OfferAt(1), OfferAt(2)]);
        await ExecuteAsync("DELETE FROM search.query_interpretations");
        await using var api = Api(("Search:InterpretationSampleRate", "1"));

        await SearchAsync(api.CreateClient(), Near("ceiling fan near me"));

        var sample = (await QueryAsync<(Guid Id, string RawQuery, string Interpreted, string ResultCounts)>(
            "SELECT id, raw_query, interpreted::text, result_counts::text FROM search.query_interpretations"))
            .Single();
        Assert.Equal("ceiling fan near me", sample.RawQuery);
        using var interpreted = JsonDocument.Parse(sample.Interpreted);
        Assert.Equal("PRODUCT", interpreted.RootElement.GetProperty("intent").GetString());
        Assert.Equal(Guid.Parse(Fans),
            interpreted.RootElement.GetProperty("categories")[0].GetProperty("id").GetGuid());
        using var counts = JsonDocument.Parse(sample.ResultCounts);
        Assert.Equal((2, 2), (counts.RootElement.GetProperty("total").GetInt32(),
            counts.RootElement.GetProperty("exactOffer").GetInt32()));
        var columns = await QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'search' AND table_name = 'query_interpretations'
            """);
        string[] personalWords = ["user", "session", "device", "lat", "lon", "origin"];
        Assert.DoesNotContain(columns,
            column => personalWords.Any(word => column.Contains(word, StringComparison.Ordinal)));

        await ExecuteAsync("UPDATE search.query_interpretations SET created_at = now() - interval '31 days'");
        var recent = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO search.query_interpretations (id, raw_query, normalized, interpreted)
            VALUES (@recent, 'fan', 'fan', '{}')
            """, new { recent });
        await RunRetentionCleanupAsync();

        Assert.Equal([recent], await QueryAsync<Guid>("SELECT id FROM search.query_interpretations"));
    }

    [Fact]
    public async Task A_search_that_holds_a_phone_number_or_an_address_is_never_sampled()
    {
        // 05 §4, data minimisation: the sample keeps the words as typed (security review ST-032-ST-033).
        await ExecuteAsync("DELETE FROM search.query_interpretations");
        await using var api = Api(("Search:InterpretationSampleRate", "1"));
        var client = api.CreateClient();

        await SearchAsync(client, Near("ceiling fan 98450 12345"));
        await SearchAsync(client, Near("ceiling fan ramesh@okaxis"));
        await SearchAsync(client, Near("ceiling fan 1200 mm"));

        Assert.Equal(["ceiling fan 1200 mm"],
            await QueryAsync<string>("SELECT raw_query FROM search.query_interpretations"));
    }

    [Fact]
    public async Task A_sample_keeps_every_component_understood_with_its_exact_confidence()
    {
        // SRCH-03.3: applied and offered places and categories and the brand, unrounded, for tuning (ST-034).
        await ExecuteAsync("DELETE FROM search.query_interpretations");
        await using var api = Api(("Search:InterpretationSampleRate", "1"));
        var log = api.Services.GetRequiredService<QueryInterpretationLog>();
        var whitefield = new InterpretedLocation(Guid.Parse(WhitefieldId), "Whitefield", null, 12.97, 77.75,
            "whitefield", 0.9234);
        var interpretation = new QueryInterpretation
        {
            Raw = "crompton fan in whitefield",
            Normalized = "crompton fan",
            DetectedLocale = "en",
            Keywords = [new QueryKeyword("crompton", []), new QueryKeyword("fan", [])],
            Categories = [new InterpretedCategory(Guid.Parse(Fans), "PRODUCT", "fan", 0.9555)],
            CategorySuggestion = new InterpretedCategory(Guid.Parse(Kirana), "PRODUCT", "fan", 0.4123),
            Location = whitefield,
            LocationSuggestion = whitefield with { LocalityId = Guid.Parse(KoramangalaId), Confidence = 0.6123 },
            Brand = new InterpretedBrand("Crompton", "crompton", 0.8512),
            Intent = QueryIntent.Product,
            IntentConfidence = 0.8,
            PlaceChoice = PlaceChoiceEffect.OfferTaken,
            SearchedFor = new SearchedWords("crompton fan in whitefield", "crompton fan")
        };

        await log.MaybeRecordAsync(interpretation, [], radiusKm: 5, CancellationToken.None);

        var stored = (await QueryAsync<string>("SELECT interpreted::text FROM search.query_interpretations")).Single();
        using var interpreted = JsonDocument.Parse(stored);
        var root = interpreted.RootElement;
        Assert.Equal(0.4123, root.GetProperty("categorySuggestion").GetProperty("confidence").GetDouble());
        Assert.Equal(Guid.Parse(WhitefieldId), root.GetProperty("location").GetProperty("localityId").GetGuid());
        Assert.Equal(0.9234, root.GetProperty("location").GetProperty("confidence").GetDouble());
        Assert.Equal(Guid.Parse(KoramangalaId),
            root.GetProperty("locationSuggestion").GetProperty("localityId").GetGuid());
        Assert.Equal(("Crompton", 0.8512), (root.GetProperty("brand").GetProperty("name").GetString(),
            root.GetProperty("brand").GetProperty("confidence").GetDouble()));
        Assert.Equal("OFFERED", root.GetProperty("queryPlace").GetString()); // DEC-026 item 4
        Assert.Equal("crompton fan", root.GetProperty("searchedFor").GetString()); // DEC-110
    }

    [Fact]
    public async Task The_api_reports_ready_once_the_search_vocabulary_is_prepared()
    {
        // ARC-09.3: the load balancer routes searches here only once they don't wait for the vocabulary.
        await using var api = Api();
        var client = api.CreateClient();

        var response = await ReadinessProbe.ReadyResponseAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ready", (await JsonOfAsync(response)).GetProperty("status").GetString());
    }

    private async Task RunRetentionCleanupAsync()
    {
        var cleanup = new SearchRetentionCleanup(new TestClock(), new SearchRetentionOptions());
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await cleanup.HandleAsync(new JobExecution(Guid.CreateVersion7(), cleanup.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private Task SeedFourOffersAsync() => SeedAsync([cheapInStock, dearOutOfStock, quoted, staleInStock]);

    private List<Guid> IdsNamed(string names) => names.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(name => name switch
        {
            "cheapInStock" => cheapInStock.Id,
            "dearOutOfStock" => dearOutOfStock.Id,
            "quoted" => quoted.Id,
            _ => staleInStock.Id
        }).ToList();
}
