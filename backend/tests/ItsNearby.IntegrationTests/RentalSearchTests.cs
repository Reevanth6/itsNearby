using System.Text.Json;
using ItsNearby.Modules.Catalog.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-112 (RENT-06, DEC-088): rentals on search cards and in their shop's list, as Catalog has them when the answer is
/// made, not when the offer was indexed (INV-06).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RentalSearchTests(PostgresFixture database) : OfferIndexingTestBase(database)
{
    private const double Lat = 12.9352, Lon = 77.6245;

    private async Task<(OfferBranch Branch, Guid OfferId)> IndexedScooterAsync(ProviderApiTestHost host)
    {
        // A storefront of its own, by a fan's helper, so the scooter's document has a point to be found at.
        var (branch, _) = await IndexedFanAsync(host, (Lat, Lon));
        var body = await DanceClassAsync(branch.BranchId, "Zephyrscoot 125");
        ((Dictionary<string, object?>)body["newItem"]!)["categoryId"] = await CategoryAsync("self-drive-rentals");
        body["priceUnit"] = "day";
        body["priceUnitKn"] = "ದಿನ";
        body["attributes"] = new Dictionary<string, object?>
        {
            ["rental_min"] = 2, ["rental_min_period"] = "DAY", ["rental_id_proof"] = true,
            ["rental_driving_licence"] = true, ["rental_address_proof"] = false,
            ["rental_deposit"] = "Two thousand rupees"
        };
        body["publish"] = true;
        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token, body));
        await DeliverOfferEventAsync(offerId);
        return (branch, offerId);
    }

    private static async Task<JsonElement> GuestAsync(ProviderApiTestHost host, string path)
    {
        var response = await host.Auth.Client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return await ProviderApiTestHost.JsonAsync(response);
    }

    private static async Task<JsonElement> CardAsync(ProviderApiTestHost host, Guid offerId) =>
        (await GuestAsync(host, $"/v1/search?q=zephyrscoot&lat={Lat}&lon={Lon}")).GetProperty("results")
        .EnumerateArray().Single(card => card.TryGetProperty("offerId", out var id) && id.GetGuid() == offerId);

    [Fact]
    public async Task A_card_says_what_its_owner_says_now_whatever_was_indexed()
    {
        await using var host = Host();
        var (branch, offerId) = await IndexedScooterAsync(host);

        var unsaid = (await CardAsync(host, offerId)).GetProperty("rental");
        await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "AVAILABILITY" }, availability = "AVAILABLE" });
        var card = await CardAsync(host, offerId); // its document wasn't written again
        await ExecuteAsync("""
            UPDATE catalog.offers SET rental_confirmed_at = rental_confirmed_at - interval '6 days' WHERE id = @offerId
            """, new { offerId });
        var old = (await CardAsync(host, offerId)).GetProperty("rental");

        Assert.Equal("NOT_CONFIRMED", unsaid.GetProperty("state").GetString());
        var said = card.GetProperty("rental");
        Assert.Equal(("AVAILABLE", 2, "DAY"), (said.GetProperty("state").GetString(),
            said.GetProperty("minimum").GetInt32(), said.GetProperty("minimumPeriod").GetString()));
        Assert.Equal(["DRIVING_LICENCE", "ID_PROOF"],
            said.GetProperty("papers").EnumerateArray().Select(paper => paper.GetString()));
        Assert.Equal("day", card.GetProperty("price").GetProperty("unit").GetString());
        // The deposit is the item's page's: no free text of the terms is on a card.
        Assert.DoesNotContain("Two thousand", card.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("NOT_CONFIRMED", old.GetProperty("state").GetString());
    }

    [Fact]
    public async Task On_rent_finds_only_who_rents_it_out_and_a_home_only_businesses() // ST-113: RENT-09, RENT-10
    {
        await using var host = Host();
        var (_, offerId) = await IndexedScooterAsync(host);
        var rentals = await CategoryAsync("self-drive-rentals");
        Task<JsonElement> SearchAsync(string query) =>
            GuestAsync(host, $"/v1/search?q={Uri.EscapeDataString(query)}&lat={Lat}&lon={Lon}");

        var bikes = await SearchAsync("bike on rent");
        var homes = await SearchAsync("house on rent");
        var plain = await SearchAsync("zephyrscoot");

        // Its title says neither "bike" nor "rent".
        var cards = bikes.GetProperty("results").EnumerateArray().ToList();
        Assert.Contains(cards, card => card.TryGetProperty("offerId", out var id) && id.GetGuid() == offerId);
        Assert.All(cards, card => Assert.Contains(card.GetProperty("categories").EnumerateArray(),
            category => category.GetProperty("id").GetGuid() == rentals));
        Assert.Equal(("ITEM", "bike on rent", JsonValueKind.Null), (
            bikes.GetProperty("query").GetProperty("rental").GetString(),
            bikes.GetProperty("query").GetProperty("normalized").GetString(),
            bikes.GetProperty("query").GetProperty("didYouMean").ValueKind));
        Assert.Equal("HOME", homes.GetProperty("query").GetProperty("rental").GetString());
        Assert.Empty(homes.GetProperty("results").EnumerateArray());
        Assert.False(plain.GetProperty("query").TryGetProperty("rental", out _));
    }

    [Fact]
    public async Task The_shops_list_and_its_profile_say_it_of_its_rentals_only()
    {
        await using var host = Host();
        var (branch, offerId) = await IndexedScooterAsync(host);
        await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "AVAILABILITY" }, availability = "UNAVAILABLE" });

        var list = (await GuestAsync(host, $"/v1/branches/{branch.BranchId}/offers")).GetProperty("items");
        var preview = (await GuestAsync(host, $"/v1/branches/{branch.BranchId}")).GetProperty("offersPreview");

        foreach (var offers in new[] { list, preview })
        {
            var byId = offers.EnumerateArray().ToDictionary(offer => offer.GetProperty("id").GetGuid());
            Assert.Equal("UNAVAILABLE", byId[offerId].GetProperty("availability").GetProperty("state").GetString());
            Assert.Single(byId.Values, offer => !offer.TryGetProperty("availability", out _)); // the fan
        }
    }

    [Fact]
    public async Task Only_public_offers_in_a_rental_category_have_a_card()
    {
        await using var host = Host();
        var (branch, scooter) = await IndexedScooterAsync(host);
        var rentals = await CategoryAsync("self-drive-rentals");
        var fans = await CategoryAsync("fans");
        var source = host.Auth.Services.GetRequiredService<IRentalCardSource>();
        async Task<IEnumerable<Guid>> CardsOfAsync(params RentalQuestion[] offers) =>
            (await source.ReadAsync(offers, host.Auth.Clock.UtcNow, CancellationToken.None)).Keys;

        var found = await CardsOfAsync(new RentalQuestion(scooter, [rentals]),
            new RentalQuestion(Guid.CreateVersion7(), [rentals]));
        var notAsked = await CardsOfAsync(new RentalQuestion(scooter, [fans]), new RentalQuestion(scooter, []));
        // Its document still says rentals; the item has moved to fans.
        await ExecuteAsync("""
            UPDATE catalog.catalog_items SET category_id = @fans
            WHERE id = (SELECT catalog_item_id FROM catalog.offers WHERE id = @scooter)
            """, new { fans, scooter });
        var moved = await CardsOfAsync(new RentalQuestion(scooter, [rentals]));

        Assert.Equal([scooter], found);
        Assert.Empty(notAsked);
        Assert.Empty(moved);
        Assert.NotEqual(Guid.Empty, branch.BranchId);
    }
}
