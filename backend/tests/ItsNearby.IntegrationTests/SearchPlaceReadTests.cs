using System.Globalization;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-034, DEC-024: a query of only a place reads nearest first up to the radius (migration 0026) and cuts as before:
/// offers first, a covering area at 0 km, and each filter keeps what it passes (07 SR-2 step 3, LOC-03.1, 01 §3.5).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchPlaceReadTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Fact]
    public async Task A_place_query_cuts_offers_first_nearest_first_with_covering_areas_at_0_km()
    {
        // 07 SR-2 step 3 for a query of only a place: of 3 candidates, the offer whose area covers Whitefield
        // (its storefront 30 km away) and the two nearest; the farther offer and the branch are cut.
        var whitefield = await WhitefieldCentreAsync();
        var nearest = new[] { 1, 2, 4 }
            .Select(kilometres => OfferAt(0) with { PublicPoint = East(kilometres, whitefield) }).ToList();
        var covering = OfferAt(0) with
        {
            LocationType = "HYBRID",
            PublicPoint = East(30, whitefield),
            CoverageGeoJson = SquareAround(whitefield, 8)
        };
        var branch = BranchAt(0, "Whitefield Fans", Fans) with { PublicPoint = East(0.5, whitefield) };
        await SeedAsync([.. nearest, covering], [branch]);
        await using var api = Api(CandidateLimitOf(3));

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(new[] { covering.Id, nearest[0].Id, nearest[1].Id }.Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task Branches_fill_what_the_offers_leave_of_a_place_querys_cut()
    {
        var whitefield = await WhitefieldCentreAsync();
        var offer = OfferAt(0) with { PublicPoint = East(3, whitefield) };
        var branches = new[] { 1, 2, 4 }
            .Select(kilometres =>
                BranchAt(0, "Whitefield Fans", Fans) with { PublicPoint = East(kilometres, whitefield) })
            .ToList();
        var coveringPro = BranchAt(0, "Fan Repairs Whitefield", Fans) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(whitefield, 4)
        };
        await SeedAsync([offer], [.. branches, coveringPro]);
        await using var api = Api(CandidateLimitOf(3));

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(new[] { offer.Id, coveringPro.BranchId, branches[0].BranchId }.Order(),
            IdsOf(response).Order());
    }

    [Theory]
    [InlineData("", "offer,branch")]
    [InlineData("&resultKinds=EXACT_OFFER", "offer")]
    [InlineData("&resultKinds=PROVIDER", "branch")]
    public async Task A_place_query_finds_each_covering_service_area_once_under_its_own_kind(string filters,
        string expectedNames)
    {
        // Without a kind filter only the cell's prefix (migration 0025) tells the covering offers from the covering
        // branches: a shared prefix would return each twice, and swapped ones nothing under a kind filter (01 §3.5).
        var whitefield = await WhitefieldCentreAsync();
        var documents = new Dictionary<string, SearchDocumentFacts>
        {
            ["offer"] = ServiceAreaOf(OfferAt(0, "Fan fitting")),
            ["branch"] = ServiceAreaOf(BranchAt(0, "Fan Repairs Whitefield", Fans))
        };
        await SeedAsync([documents["offer"]], [documents["branch"]]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield", filters));

        Assert.Equal(expectedNames.Split(',').Select(name => documents[name].Id).Order(), IdsOf(response).Order());

        SearchDocumentFacts ServiceAreaOf(SearchDocumentFacts facts) => facts with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(whitefield, 4)
        };
    }

    [Fact]
    public async Task A_place_query_finds_the_storefronts_at_its_radius_in_every_direction()
    {
        // LOC-03.1 with the reads ending at the box around the radius (migration 0026): 4.9 km from Whitefield in
        // eight directions, all in the first ring; 5.2 km is past it.
        var whitefield = await WhitefieldCentreAsync();
        var atEdge = Enumerable.Range(0, 8)
            .Select(octant => OfferAt(0) with { PublicPoint = Towards(octant * 45, 4.9, whitefield) }).ToList();
        var pastEdge = OfferAt(0) with { PublicPoint = Towards(45, 5.2, whitefield) };
        await SeedAsync([.. atEdge, pastEdge]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(5, response.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal(atEdge.Select(offer => offer.Id).Order(), IdsOf(response).Order());
    }

    [Theory]
    [InlineData("&resultKinds=PROVIDER", "branch")]
    [InlineData("&resultKinds=EXACT_OFFER", "fixedCheap,fixedDear,quoted")]
    [InlineData("&minPrice=1000", "fixedDear")]
    [InlineData("&maxPrice=1000", "fixedCheap")]
    [InlineData("&priceType=QUOTE", "quoted")]
    [InlineData("&inStockOnly=true", "fixedCheap")]
    [InlineData("&minRating=4", "fixedCheap")]
    [InlineData("&verifiedOnly=true", "fixedDear,branch")]
    [InlineData("&minRating=3&verifiedOnly=true", "branch")]
    public async Task A_place_query_keeps_only_what_its_filters_match(string filters, string expectedNames)
    {
        // 01 §3.5 on the nearest-first reads: a kind left out isn't read, nor a branch under a price or stock filter;
        // each filter keeps what it passes, whether the planner reads its index (ix_sd_price, migration 0026) or not.
        var whitefield = await WhitefieldCentreAsync();
        var documents = new Dictionary<string, SearchDocumentFacts>
        {
            ["fixedCheap"] = OfferAt(0) with
            {
                PublicPoint = East(1, whitefield),
                PriceType = "FIXED",
                PriceAmount = 500,
                RatingAvg = 4.5m,
                StockStatus = "IN_STOCK",
                StockConfirmedAt = DateTimeOffset.UtcNow
            },
            ["fixedDear"] = OfferAt(0) with
            {
                PublicPoint = East(2, whitefield),
                PriceType = "FIXED",
                PriceAmount = 2000,
                IsVerifiedProvider = true
            },
            ["quoted"] = OfferAt(0) with { PublicPoint = East(3, whitefield), PriceType = "QUOTE" },
            ["branch"] = BranchAt(0, "Whitefield Fans", Fans) with
            {
                PublicPoint = East(1, whitefield),
                IsVerifiedProvider = true,
                RatingAvg = 3.5m
            }
        };
        await SeedAsync([documents["fixedCheap"], documents["fixedDear"], documents["quoted"]], [documents["branch"]]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield", filters));

        // A branch document's id is its branch's, which its card carries.
        Assert.Equal(expectedNames.Split(',').Select(name => documents[name].Id).Order(), IdsOf(response).Order());
    }

    /// <summary>A candidate cut, and pages to match it (07 §4.2: no page passes the cut).</summary>
    private static (string, string)[] CandidateLimitOf(int limit)
    {
        var value = limit.ToString(CultureInfo.InvariantCulture);
        return [("Search:RankCandidateLimit", value), ("Search:Paging:SignedInMaxResults", value),
            ("Search:Paging:GuestMaxResults", value), ("Search:Paging:DefaultLimit", value),
            ("Search:Paging:MaxLimit", value)];
    }

    /// <summary>A search from <paramref name="place"/>.</summary>
    private static string NearPlace(GeoPoint place, string query, string extra = "") =>
        string.Create(CultureInfo.InvariantCulture,
            $"/v1/search?q={Uri.EscapeDataString(query)}&lat={place.Lat}&lon={place.Lon}{extra}");
}
