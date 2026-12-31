using System.Reflection;
using System.Text.Json;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// The search contract's invariants (03 §4.7). The ResultCard is one flat record per 03 §4.7, so the kind-specific
/// rules are checked on what it serialises to; that the search fills it correctly per kind is in SearchCardsTests.
/// </summary>
public sealed class SearchContractTests
{
    private static readonly string[] ForbiddenRankingInputs =
        ["Plan", "Tier", "Entitlement", "Payment", "Sponsor", "Credit", "Billing", "Subscription"];

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_card_without_offer_details_serialises_no_price_stock_model_or_brand()
    {
        // SRCH-05.1: a potential seller's card leaves the offer fields out of the JSON entirely.
        var json = JsonSerializer.SerializeToElement(CardOf("POTENTIAL_SELLER", "STOREFRONT"), ApiJson);

        string[] offerFields = ["price", "stock", "model", "brand", "offerId", "catalogItemId", "offerSlug", "title"];
        Assert.All(offerFields, field => Assert.False(json.TryGetProperty(field, out _), field));
    }

    [Fact]
    public void A_service_area_card_serialises_no_distance_but_says_it_covers_your_area()
    {
        // LOC-05.1, 07 SR-3: distance is left out for SERVICE_AREA_ONLY; "covers your area" replaces it.
        var json = JsonSerializer.SerializeToElement(
            CardOf("PROVIDER", "SERVICE_AREA_ONLY") with { CoversYourArea = true }, ApiJson);

        Assert.False(json.TryGetProperty("distanceKm", out _));
        Assert.True(json.GetProperty("coversYourArea").GetBoolean());
    }

    [Fact]
    public void Public_search_types_have_no_coordinate_or_address_fields_on_a_result()
    {
        // LOC-05.1, ARC-02.5: no card exposes a provider's coordinates or address in any public response.
        Type[] resultTypes = [typeof(ResultCard), typeof(CardCategory), typeof(CardPrice), typeof(CardStock),
            typeof(CardRental), typeof(CardRating), typeof(CardPlatformRating)];

        Assert.All(resultTypes.SelectMany(type => type.GetProperties()), property =>
            Assert.False(property.Name is "Lat" or "Lon" or "Latitude" or "Longitude" or "Point"
                || property.Name.Contains("Address", StringComparison.OrdinalIgnoreCase), property.Name));
    }

    [Theory]
    [InlineData(typeof(SearchQuery))]
    [InlineData(typeof(SearchFilters))]
    public void The_search_request_has_no_plan_or_payment_input(Type requestType)
    {
        // D010, SRCH-04.1: a search request cannot carry money or plan state.
        Assert.DoesNotContain(requestType.GetProperties(), property => IsForbidden(property.Name));
    }

    [Theory]
    [InlineData("ItsNearby.Modules.Search.SearchCandidate")]
    [InlineData("ItsNearby.Modules.Search.RankingContext")]
    [InlineData("ItsNearby.Modules.Search.ResultPlaces")]
    [InlineData("ItsNearby.Modules.Search.SearchWeights")]
    [InlineData("ItsNearby.Modules.Search.SearchSignals")]
    public void Ranking_takes_no_plan_entitlement_or_payment_input(string rankingInputTypeName)
    {
        // D010, SRCH-04.1: everything the ranker reads (the candidates, its context and its weights) has no
        // plan, entitlement, sponsorship or payment field, so organic ranking cannot depend on money.
        var rankingInput = typeof(SearchModule).Assembly.GetType(rankingInputTypeName, throwOnError: true)!;
        var properties = rankingInput.GetProperties(BindingFlags.Public | BindingFlags.NonPublic
                                                    | BindingFlags.Instance);

        Assert.NotEmpty(properties);
        Assert.DoesNotContain(properties, property => IsForbidden(property.Name));
    }

    [Fact]
    public void A_search_defaults_to_20_results_per_page_with_auto_expansion()
    {
        // API-20.1: limit 20 by default; LOC-03: the radius ladder unless the user picks a radius.
        var query = new SearchQuery { Q = "plumber", Lat = 12.93, Lon = 77.62 };

        Assert.Equal(20, query.Limit);
        Assert.True(query.AutoExpand);
        Assert.Null(query.RadiusKm);
    }

    [Fact]
    public void The_search_location_reports_the_radius_used_and_where_it_expanded_from()
    {
        // LOC-03.1: the UI shows "Showing results within 10 km" when the ladder expanded from 5 km.
        var location = new SearchLocation(new SearchPoint(12.935, 77.624), "DEVICE", RadiusKm: 10,
            RadiusExpandedFromKm: 5, AutoExpanded: true, RadiusMode: "AUTO");

        var json = JsonSerializer.SerializeToElement(location, ApiJson);

        Assert.Equal(10, json.GetProperty("radiusKm").GetInt32());
        Assert.Equal(5, json.GetProperty("radiusExpandedFromKm").GetInt32());
        Assert.True(json.GetProperty("autoExpanded").GetBoolean());
    }

    [Fact]
    public void Third_party_attributions_name_their_source_text_and_logo()
    {
        // OD-04, 03 §4.7: a licensed third-party result is shown with its source's attribution.
        var meta = new SearchMeta("OK", [new SearchAttribution("Licensed places", "Data © Licensed places", null)]);

        var attribution = JsonSerializer.SerializeToElement(meta, ApiJson).GetProperty("attributions")[0];

        Assert.Equal("Licensed places", attribution.GetProperty("source").GetString());
        Assert.Equal("Data © Licensed places", attribution.GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, attribution.GetProperty("logoUrl").ValueKind);
    }

    private static bool IsForbidden(string propertyName) =>
        ForbiddenRankingInputs.Any(word => propertyName.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static ResultCard CardOf(string resultKind, string locationType) => new()
    {
        ResultKind = resultKind,
        Group = "MAY_SELL",
        Source = "FIRST_PARTY",
        BranchId = Guid.CreateVersion7(),
        BusinessId = Guid.CreateVersion7(),
        Name = "Ravi Plumbing",
        LocationType = locationType,
        Categories = [new CardCategory(Guid.CreateVersion7(), "Plumbing")],
        IsVerifiedProvider = true,
        ManagementStatus = "MANAGED"
    };
}
