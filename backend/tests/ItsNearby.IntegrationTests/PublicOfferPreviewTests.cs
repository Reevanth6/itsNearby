using System.Net;
using System.Text.Json;
using static ItsNearby.IntegrationTests.JsonScan;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 4: API-21.1's <c>offersPreview</c> (design §12) on the profile and on the provider's preview, and
/// the LOC-05.3 scanner over every guest offer answer of a service-area provider (S-8, ARC-02.5).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PublicOfferPreviewTests(PostgresFixture database) : PublicOfferTestBase(database)
{
    /// <summary>A private address in another locality than the branch's public one (Koramangala).</summary>
    private static readonly object HsrHome = new
    {
        line1 = "17, 27th Main", line2 = "HSR Layout Sector 2", landmark = "Behind the lake park", pincode = "560102"
    };

    private static readonly string[] HsrValues = ["27th Main", "HSR", "Sector 2", "lake park", "560102"];

    private static readonly string[] CardFields =
        ["brand", "categoryId", "id", "images", "model", "price", "slug", "stock", "title"];

    [Fact]
    public async Task A_profile_previews_its_ten_newest_confirmed_offers()
    {
        // §12: up to 10 cards, newest confirmation first; the eleventh, the oldest, is left for API-21.2.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var now = DateTimeOffset.UtcNow;
        var newestFirst = new List<Guid>();
        for (var minutes = 1; minutes <= 11; minutes++)
        {
            var fan = await PublishedFanAsync(host, branch, $"Fan model {(char)('a' + minutes)}");
            await PriceConfirmedAsync(fan, now.AddMinutes(-minutes));
            newestFirst.Add(fan);
        }

        var profile = await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}");

        Assert.Equal(newestFirst.Take(10), IdsOf(profile.GetProperty("offersPreview")));
    }

    [Fact]
    public async Task A_confirmation_before_the_last_management_change_doesnt_order_the_preview()
    {
        // S-9, security code review C-19: the previous management's confirmation counts as none, so its offer ranks
        // with the never-confirmed (by id), after the new management's.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var changedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var neverConfirmed = await PublishedFanAsync(host, branch, "Fan model a");
        var confirmedBefore = await PublishedFanAsync(host, branch, "Fan model b");
        var confirmedAfter = await PublishedFanAsync(host, branch, "Fan model c");
        await ManagementAsync(branch.BusinessId, "MANAGED", changedAt);
        await ExecuteAsync(
            "UPDATE catalog.offers SET price_confirmed_at = NULL, stock_confirmed_at = NULL WHERE id = @id",
            new { id = neverConfirmed });
        await PriceConfirmedAsync(confirmedBefore, changedAt.AddSeconds(-1));
        await PriceConfirmedAsync(confirmedAfter, changedAt.AddMinutes(1));

        var profile = await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}");

        Assert.Equal([confirmedAfter, neverConfirmed, confirmedBefore], IdsOf(profile.GetProperty("offersPreview")));
    }

    [Fact]
    public async Task While_nobody_manages_the_business_its_history_still_orders_the_preview()
    {
        // DEC-073 item 4 (BUG-032): each price says when it was last confirmed, so the newest stays first.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var changedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        var older = await PublishedFanAsync(host, branch, "Fan model a");
        var newer = await PublishedFanAsync(host, branch, "Fan model b");
        await ManagementAsync(branch.BusinessId, "UNMANAGED", changedAt);
        await PriceConfirmedAsync(older, changedAt.AddDays(-2));
        await PriceConfirmedAsync(newer, changedAt.AddDays(-1));

        var profile = await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}");

        Assert.Equal([newer, older], IdsOf(profile.GetProperty("offersPreview")));
    }

    [Fact]
    public async Task A_profile_without_public_offers_previews_none()
    {
        // §12: no offers → [] ("No products listed yet. Call to ask."); a draft offer isn't one.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));

        var profile = await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}");

        Assert.Equal(0, profile.GetProperty("offersPreview").GetArrayLength());
    }

    [Fact]
    public async Task The_providers_preview_shows_the_offers_customers_see()
    {
        // ST-053's public-preview is built by the profile's builder, so it carries the same offersPreview.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan");

        var response = await host.SendAsync(HttpMethod.Get, $"{Branches}/{branch.BranchId}/public-preview",
            branch.Owner.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([fan], IdsOf((await ProviderApiTestHost.JsonAsync(response)).GetProperty("offersPreview")));
    }

    [Fact]
    public async Task No_offer_answer_of_a_service_area_provider_holds_its_place()
    {
        // LOC-05.3, S-8: the list, the detail and the profile's preview hold no location key, nothing of the
        // private address and no phone; the locality shown is the public one, not the private address's.
        await using var host = Host();
        var branch = await PublicBranchAsync(host, HsrHome);
        var fan = await PublishedFanAsync(host, branch, "Usha fan");
        var dance = await PublishedClassAsync(host, branch);

        JsonElement[] answers =
        [
            await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}/offers"),
            await GuestJsonAsync(host, $"/v1/offers/{fan}"),
            await GuestJsonAsync(host, $"/v1/offers/{dance}?lang=kn"),
            (await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}")).GetProperty("offersPreview"),
        ];

        Assert.All(answers, answer =>
        {
            Assert.Empty(KeysOf(answer).Intersect(BranchPreviewApiTests.LocationKeys));
            var values = StringValuesOf(answer).ToList();
            Assert.DoesNotContain(values, value => HsrValues.Any(value.Contains) || HoldsAPhone(value));
        });
        Assert.Equal("Koramangala", answers[1].GetProperty("branch").GetProperty("localityName").GetString());
    }

    [Fact]
    public async Task An_offer_card_holds_only_the_allowlisted_fields()
    {
        // ARC-02.5, §12's OfferCard: never a SKU, a quantity, an actor or a place; the detail adds its own.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan", change: body => body["sku"] = "SKU-USHA-1");
        await ExecuteAsync("UPDATE catalog.offers SET valid_until = now() + interval '30 days' WHERE id = @fan",
            new { fan });

        var card = (await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}/offers")).GetProperty("items")[0];
        var detail = await GuestJsonAsync(host, $"/v1/offers/{fan}");

        Assert.Equal(Sorted([.. CardFields, "validUntil"]), NamesOf(card));
        Assert.Equal(["amount", "confirmedAt", "currency", "freshness", "type"], NamesOf(card.GetProperty("price")));
        Assert.Equal(["confirmedAt", "freshness", "status"], NamesOf(card.GetProperty("stock")));
        Assert.Equal(Sorted([.. CardFields, "validUntil", "attributes", "batches", "branch"]), NamesOf(detail));
        Assert.DoesNotContain(StringValuesOf(detail), value => value.Contains("SKU-USHA-1"));
    }

    private static List<string> Sorted(IEnumerable<string> names) => names.Order(StringComparer.Ordinal).ToList();
}
