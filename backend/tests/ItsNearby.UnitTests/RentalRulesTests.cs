using System.Text.Json.Nodes;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-110: the rent's period and the shortest rental of an offer in a rental category (RENT-02).</summary>
public sealed class RentalRulesTests
{
    private static readonly AttributeRule[] RentalAttributes =
    [
        new(RentalRules.MinimumKey, AttributeDataTypes.Number, null, false, false),
        new(RentalRules.MinimumPeriodKey, AttributeDataTypes.Enum, ["HOUR", "DAY", "WEEK", "MONTH"], false, false)
    ];

    private static Dictionary<string, string> CodesOf(OfferPrice price, JsonObject? terms = null,
        bool isRental = true, string? failedBefore = null, AttributeRule[]? of = null)
    {
        var rules = new CategoryRules(Guid.NewGuid(), "Self-drive rentals", "SERVICE", ["FIXED", "STARTING_AT"], false,
            false, false, false, false, isRental ? of ?? RentalAttributes : [],
            new CategoryFreshness(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90)));
        var check = new FieldCheck(new CatalogOptions(), DateTimeOffset.UnixEpoch);
        if (failedBefore is not null) check.Fail(failedBefore, "too_long");
        RentalRules.Check(price, terms ?? [], rules, check);
        return check.Errors.ToDictionary(error => error.Field, error => error.Code);
    }

    private static OfferPrice Rent(string? unit, string type = "FIXED") => new(type, 400, null, unit, null, null, null);

    [Theory]
    [InlineData("hour")]
    [InlineData("day")]
    [InlineData("week")]
    [InlineData("month")]
    public void A_rent_is_per_hour_day_week_or_month(string unit)
    {
        Assert.Empty(CodesOf(Rent(unit)));
        Assert.Empty(CodesOf(Rent(unit, "STARTING_AT")));
    }

    [Theory]
    [InlineData(null, "required")]
    [InlineData("Day", "invalid")]
    [InlineData("night", "invalid")]
    public void Any_other_unit_is_refused(string? unit, string code)
    {
        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = code }, CodesOf(Rent(unit)));
    }

    [Fact]
    public void A_category_that_counts_no_hours_takes_no_rent_by_the_hour()
    {
        // ST-114: a PG's periods are the day, the week and the month (migration 0074).
        AttributeRule[] stay =
        [
            RentalAttributes[0], RentalAttributes[1] with { EnumValues = ["DAY", "WEEK", "MONTH"] }
        ];

        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "invalid" }, CodesOf(Rent("hour"), of: stay));
        Assert.Empty(CodesOf(Rent("month"), of: stay));
    }

    [Fact]
    public void A_category_whose_periods_were_left_out_takes_no_rent_and_fails_no_save()
    {
        // A mistake in the taxonomy's rows: refused as a wrong unit, never a crash or any unit at all.
        AttributeRule[] withoutChoices = [RentalAttributes[0], RentalAttributes[1] with { EnumValues = null }];

        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "invalid" },
            CodesOf(Rent("day"), of: withoutChoices));
    }

    [Fact]
    public void A_type_without_a_unit_is_left_to_the_categorys_price_types()
    {
        Assert.Empty(CodesOf(Rent(null, "HOURLY")));
        Assert.Empty(CodesOf(Rent(null, "QUOTE")));
    }

    [Fact]
    public void Another_category_takes_any_unit_and_none()
    {
        Assert.Empty(CodesOf(Rent("plate"), new JsonObject { [RentalRules.MinimumKey] = 0.5m }, isRental: false));
        Assert.Empty(CodesOf(Rent(null), isRental: false));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1000, false)]
    [InlineData(1.5, false)]
    public void The_shortest_rental_is_a_whole_number_from_1_to_999(double count, bool isTaken)
    {
        var terms = new JsonObject
        {
            [RentalRules.MinimumKey] = (decimal)count, [RentalRules.MinimumPeriodKey] = "DAY"
        };

        var expected = isTaken ? [] : new Dictionary<string, string> { ["attributes.rental_min"] = "out_of_range" };
        Assert.Equal(expected, CodesOf(Rent("day"), terms));
    }

    [Fact]
    public void The_shortest_rental_needs_its_number_and_its_period()
    {
        Assert.Equal(new Dictionary<string, string> { ["attributes.rental_min_period"] = "required" },
            CodesOf(Rent("day"), new JsonObject { [RentalRules.MinimumKey] = 2m }));
        Assert.Equal(new Dictionary<string, string> { ["attributes.rental_min"] = "required" },
            CodesOf(Rent("day"), new JsonObject { [RentalRules.MinimumPeriodKey] = "DAY" }));
    }

    [Fact]
    public void A_field_that_already_failed_keeps_its_first_problem()
    {
        Assert.Equal(new Dictionary<string, string> { ["priceUnit"] = "too_long" },
            CodesOf(Rent("a very long unit indeed"), failedBefore: "priceUnit"));
    }
}
