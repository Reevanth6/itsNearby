using ItsNearby.Modules.Search.Contracts;

namespace ItsNearby.ArchitectureTests;

public sealed class SearchContractTests
{
    private static readonly string[] ForbiddenRankingInputs = ["Plan", "Tier", "Entitlement", "Payment", "Sponsor", "Credit"];

    [Fact]
    public void Result_card_has_no_price_stock_or_model_fields()
    {
        // SRCH-05.1: potential-seller cards never carry price, stock or model. The shared card type
        // therefore has no such fields; exact-offer details travel in a separate, typed payload.
        var propertyNames = typeof(ResultCard).GetProperties().Select(property => property.Name).ToList();

        Assert.DoesNotContain(propertyNames, name =>
            name.Contains("Price", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Stock", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Model", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Result_card_has_no_coordinate_or_address_fields()
    {
        // LOC-05.1: service-area-only providers never expose coordinates or address in any public response.
        Assert.DoesNotContain(typeof(ResultCard).GetProperties(), property =>
            property.Name is "Lat" or "Lon" or "Latitude" or "Longitude" or "Address");
    }

    [Fact]
    public void Search_query_has_no_plan_or_payment_input()
    {
        // D010, SRCH-04.1: the ranking input cannot carry money or plan state.
        Assert.DoesNotContain(typeof(SearchQuery).GetProperties(), property =>
            ForbiddenRankingInputs.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Service_area_only_card_carries_no_distance_but_says_it_covers_your_area()
    {
        // LOC-05.1, 07 SR-3: distance is null for SERVICE_AREA_ONLY; "covers your area" replaces it.
        var card = new ResultCard(ResultKind.Provider, Guid.CreateVersion7(), "Ravi Plumbing", "SERVICE_AREA_ONLY",
            DistanceKm: null, CoversYourArea: true, IsVerifiedProvider: true);

        Assert.Null(card.DistanceKm);
        Assert.True(card.CoversYourArea);
    }

    [Fact]
    public void Search_query_defaults_to_20_results_per_page()
    {
        // API-01.4 default page size; guests page through at most 10 pages / 200 results (01 §3.7).
        var query = new SearchQuery("plumber", 12.93, 77.62, RadiusKm: null, AutoExpand: true, Lang: "en", Cursor: null);

        Assert.Equal(20, query.Limit);
    }

    [Fact]
    public void Search_result_reports_the_radius_used_and_where_it_expanded_from()
    {
        // LOC-03.1: the UI shows "Showing results within 10 km" when the ladder expanded from 5 km.
        var result = new SearchResult(RadiusKm: 10, RadiusExpandedFromKm: 5, Results: [], NextCursor: null);

        Assert.Equal(10, result.RadiusKm);
        Assert.Equal(5, result.RadiusExpandedFromKm);
        Assert.Empty(result.Results);
        Assert.Null(result.NextCursor);
    }
}
