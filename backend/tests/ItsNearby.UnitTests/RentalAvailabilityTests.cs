using System.Text.Json;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-111 (RENT-03, RENT-04, DEC-086): what a rental reads as, and what an owner may say.</summary>
public sealed class RentalAvailabilityTests
{
    private static readonly TimeSpan FiveDays = TimeSpan.FromDays(5);

    /// <summary>28 December 2026, 00:00 in India.</summary>
    private static readonly DateTimeOffset DueDay = new(2026, 12, 27, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Due = new(2026, 12, 28);

    private static RentalAvailabilityDto Read(string? status, DateTimeOffset? confirmedAt, DateTimeOffset now,
        DateOnly? from = null) => RentalAvailability.StateOf(new RentalFact(status, from, confirmedAt), FiveDays, now);

    [Fact]
    public void Available_is_current_for_the_window_to_its_exact_end_and_then_never_shown()
    {
        var confirmed = DueDay;

        var last = Read("AVAILABLE", confirmed, confirmed + FiveDays);
        var after = Read("AVAILABLE", confirmed, confirmed + FiveDays + TimeSpan.FromTicks(10));

        Assert.Equal(new RentalAvailabilityDto("AVAILABLE", null, confirmed, confirmed + FiveDays), last);
        Assert.Equal(new RentalAvailabilityDto("NOT_CONFIRMED", null, confirmed, null), after);
    }

    [Fact]
    public void A_rental_due_back_doesnt_become_available_by_itself()
    {
        var confirmed = DueDay.AddDays(-40); // a date stays current however long ago it was said

        Assert.Equal(new RentalAvailabilityDto("FROM_DATE", Due, confirmed, null),
            Read("FROM_DATE", confirmed, DueDay.AddTicks(-1), Due));
        Assert.Equal(new RentalAvailabilityDto("DUE_BACK", Due, confirmed, null),
            Read("FROM_DATE", confirmed, DueDay, Due));
        // The database refuses one without its date; read anyway, it is due back, never available.
        Assert.Equal("DUE_BACK", Read("FROM_DATE", confirmed, DueDay).State);
    }

    [Fact]
    public void Not_available_stays_until_it_is_changed()
    {
        var confirmed = DueDay.AddDays(-400);

        Assert.Equal(new RentalAvailabilityDto("UNAVAILABLE", null, confirmed, null),
            Read("UNAVAILABLE", confirmed, DueDay));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("AVAILABLE")]
    [InlineData("FROM_DATE")]
    [InlineData("UNAVAILABLE")]
    public void Without_a_confirmation_that_counts_nothing_is_said(string? status)
    {
        Assert.Equal(new RentalAvailabilityDto("NOT_CONFIRMED", null, null, null), Read(status, null, DueDay, Due));
    }

    [Fact]
    public void A_search_card_has_only_the_terms_its_shop_gave() // ST-112
    {
        var availability = new RentalAvailabilityDto("UNAVAILABLE", null, DueDay, null);

        var none = RentalCards.CardOf(availability, """{"rental_id_proof": false, "rental_deposit": "Two thousand"}""");
        var all = RentalCards.CardOf(availability, """
            {"rental_min": 2, "rental_min_period": "DAY", "rental_address_proof": true, "rental_driving_licence": true}
            """);

        Assert.Equal((availability, null, null), (none.Availability, none.Minimum, none.MinimumPeriod));
        Assert.Empty(none.Papers);
        Assert.Equal((2, "DAY"), (all.Minimum, all.MinimumPeriod));
        Assert.Equal(["DRIVING_LICENCE", "ADDRESS_PROOF"], all.Papers);
    }

    [Theory]
    [InlineData("""{"rental_min": 2}""")]
    [InlineData("""{"rental_min_period": "DAY"}""")]
    [InlineData("""{"rental_min": "2", "rental_min_period": "DAY"}""")]
    [InlineData("""{"rental_min": 2, "rental_min_period": 7}""")]
    [InlineData("""{"rental_min": 2.5, "rental_min_period": "DAY"}""")]
    [InlineData("""{"rental_min": 0, "rental_min_period": "DAY"}""")]
    [InlineData("""{"rental_min": 1000, "rental_min_period": "DAY"}""")]
    [InlineData("""{"rental_min": 1e400, "rental_min_period": "DAY"}""")]
    public void A_shortest_rental_that_cant_be_read_is_left_out_and_fails_no_search(string attributes) // ST-112
    {
        var card = RentalCards.CardOf(new RentalAvailabilityDto("UNAVAILABLE", null, DueDay, null), attributes);

        Assert.Equal((null, null), (card.Minimum, card.MinimumPeriod));
    }

    private static readonly AttributeRule Period =
        new(RentalRules.MinimumPeriodKey, AttributeDataTypes.Enum, ["DAY"], false, false);

    private static CategoryRules Rules(bool isRental) => new(Guid.NewGuid(), "Self-drive rentals", "SERVICE",
        ["FIXED"], false, false, false, false, false,
        isRental ? [Period] : [],
        new CategoryFreshness(FiveDays, FiveDays, FiveDays));

    private static string[] Problems(string? status, DateOnly? from = null, bool isRental = true) =>
        RentalAvailability.Check(new RentalChange(status, from), Rules(isRental), DueDay, new CatalogOptions())
            .Select(error => $"{error.Field} {error.Code}").ToArray();

    [Fact]
    public void An_owner_says_one_of_three_things_of_a_rental()
    {
        Assert.Empty(Problems("AVAILABLE"));
        Assert.Empty(Problems("UNAVAILABLE"));
        Assert.Empty(Problems("FROM_DATE", Due.AddDays(1)));
        Assert.Equal(["availability required"], Problems(null));
        Assert.Equal(["fields not_a_rental"], Problems("AVAILABLE", isRental: false));
        Assert.Equal(["fields not_a_rental"], RentalAvailability.Check(new RentalChange("AVAILABLE", null), null,
            DueDay, new CatalogOptions()).Select(error => $"{error.Field} {error.Code}"));
    }

    [Fact]
    public void A_date_is_after_today_in_India_within_a_year_and_only_with_from_date()
    {
        Assert.Equal(["availableFrom required"], Problems("FROM_DATE"));
        Assert.Equal(["availableFrom invalid"], Problems("AVAILABLE", Due.AddDays(1)));
        Assert.Equal(["availableFrom out_of_range"], Problems("FROM_DATE", Due));
        Assert.Empty(Problems("FROM_DATE", Due.AddDays(365)));
        Assert.Equal(["availableFrom out_of_range"], Problems("FROM_DATE", Due.AddDays(366)));
    }

    [Fact]
    public void A_confirm_body_carries_an_availability_only_with_its_field()
    {
        static ConfirmRequest Of(string json) => ConfirmReader.Read(JsonDocument.Parse(json).RootElement).Value!;
        static string[] Refused(string json) => ConfirmReader.Read(JsonDocument.Parse(json).RootElement).Error!.Errors!
            .Select(error => $"{error.Field} {error.Code}").ToArray();

        Assert.Equal(new RentalChange("FROM_DATE", Due), Of("""
            {"fields": ["AVAILABILITY"], "availability": "FROM_DATE", "availableFrom": "2026-12-28"}
            """).Rental);
        Assert.Null(Of("""{"fields": ["PRICE"]}""").Rental);
        Assert.Equal(["availability invalid"], Refused("""{"fields": ["AVAILABILITY"], "availability": "MAYBE"}"""));
        Assert.Equal(["availableFrom invalid"], Refused("""
            {"fields": ["AVAILABILITY"], "availability": "FROM_DATE", "availableFrom": "28-12-2026"}
            """));
        Assert.Equal(["availability invalid", "availableFrom invalid"], Refused("""
            {"fields": ["PRICE"], "availability": "AVAILABLE", "availableFrom": "2026-12-28"}
            """));
    }
}
