using System.Text.Json.Nodes;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-114 (DEC-091): a kind of room, and where a women's PG may be listed. The API: StayOfferTests.</summary>
public sealed class StayRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 6, 0, 0, TimeSpan.Zero);

    private static CategoryRules Rules(params string[] keys) => new(Guid.NewGuid(), "PG, hostels & co-living",
        "SERVICE", ["FIXED"], false, false, false, false, false,
        [.. keys.Select(key => new AttributeRule(key, AttributeDataTypes.Boolean, null, false, false))],
        TestVocabulary.DefaultFreshness);

    private static string[] Problems(JsonObject attributes, string locationType)
    {
        var check = new FieldCheck(new CatalogOptions(), Now);
        StayRules.Check(attributes, locationType, check);
        return [.. check.Errors.Select(error => $"{error.Field} {error.Code}")];
    }

    [Theory]
    [InlineData("STOREFRONT")]
    [InlineData("HYBRID")] // it shows its shop's address too
    public void A_room_for_women_needs_a_branch_that_shows_only_its_area(string locationType)
    {
        var women = new JsonObject { ["stay_for"] = "WOMEN" };

        Assert.Equal(["attributes.stay_for needs_area_only"], Problems(women, locationType));
        Assert.Empty(Problems(women, "SERVICE_AREA_ONLY"));
    }

    [Theory]
    [InlineData("MEN")]
    [InlineData("ANYONE")]
    [InlineData(null)] // a service apartment, or a value already refused as missing
    public void Any_other_room_may_be_anywhere(string? who) =>
        Assert.Empty(Problems(who is null ? [] : new JsonObject { ["stay_for"] = who }, "STOREFRONT"));

    [Fact]
    public void Says_who_can_stay_and_what_is_included_in_one_order()
    {
        var stay = StayRules.Of(Rules("stay_food"), """
            {"stay_housekeeping": true, "stay_ac": false, "stay_for": "MEN", "stay_food": true, "stay_wifi": true}
            """)!;

        Assert.Equal("MEN", stay.For);
        Assert.Equal(["FOOD", "WIFI", "HOUSEKEEPING"], stay.Included);
    }

    [Fact]
    public void Only_a_stay_says_so()
    {
        Assert.Null(StayRules.Of(Rules("rental_min_period"), """{"stay_food": true}"""));
        Assert.Null(StayRules.Of(null, "{}")); // a category hidden since
        Assert.False(StayRules.IsStay(null));
    }

    [Fact]
    public void Odd_stored_values_are_left_out_and_fail_no_page()
    {
        var stay = StayRules.Of(Rules("stay_food"), """{"stay_for": 7, "stay_food": "yes", "stay_wifi": 1}""")!;

        Assert.Null(stay.For);
        Assert.Empty(stay.Included);
    }
}
