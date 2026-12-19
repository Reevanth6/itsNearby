namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 3 <c>GET /v1/search</c> (API-20.1) end to end: an offer card's price details from the columns of
/// migration 0059 (design §13.6; A-12, A-13).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferCardApiTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Theory]
    [InlineData("en", "fitting")]
    [InlineData("kn", "ಅಳವಡಿಕೆ")]
    public async Task An_offer_card_shows_its_range_and_unit_from_the_document_in_the_requests_language(string lang,
        string unit)
    {
        // ST-060 design §13.6 (A-12, A-13): the columns of migration 0059, read for the page's offers only.
        var offer = OfferAt(2) with
        {
            PriceType = "STARTING_AT",
            PriceAmount = 299,
            PriceMaxAmount = 999,
            PriceUnit = "fitting",
            PriceUnitKn = "ಅಳವಡಿಕೆ",
            PriceConfirmedAt = DateTimeOffset.UtcNow.AddDays(-1)
        };
        await SeedAsync([offer]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan", $"&lang={lang}"));

        var price = Assert.Single(ResultsOf(response)).GetProperty("price");
        Assert.Equal((299m, 999m, unit), (price.GetProperty("amount").GetDecimal(),
            price.GetProperty("maxAmount").GetDecimal(), price.GetProperty("unit").GetString()));
        Assert.False(price.TryGetProperty("minHours", out _));
    }
}
