using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2: <c>OfferingChanged</c> (EVT-15, design §13.1) from a PATCH, written in the PATCH's transaction for
/// an offer published before or after it, naming public fields only, with ids and no value.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferEventTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task A_patch_of_a_published_offer_names_the_public_fields_it_changed()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();

        var renamed = await PatchedOfferAsync(host, branch.Owner.Token, offer, new
        {
            titleOverride = "Festiva fan", priceAmount = 2399, validUntil = DateTimeOffset.UtcNow.AddDays(30)
        });
        var skuOnly = await PatchedOfferAsync(host, branch.Owner.Token, renamed, new { sku = "F-9" });
        var otherModel = await PatchedOfferAsync(host, branch.Owner.Token, skuOnly,
            new { newItem = new { model = "Festiva 1400" } });

        Assert.Equal(
        [
            ("PUBLISHED", "status", 1), ("PUBLISHED", "title,price,validity", 2),
            ("PUBLISHED", "title", otherModel.GetProperty("version").GetInt32())
        ], await OfferEventsAsync(offerId));
    }

    [Fact]
    public async Task The_event_carries_ids_and_names_only()
    {
        // §13.1, §18: no SKU, quantity, price, title or location in the payload; the actor is the envelope's.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["publish"] = true;
        body["sku"] = "SECRET-SKU";
        body["stockQuantity"] = 7;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();

        var payload = JsonDocument.Parse(await ScalarAsync<string>(
            "SELECT payload::text FROM platform.outbox_events WHERE aggregate_id = @offerId", new { offerId }))
            .RootElement;
        var actor = await ScalarAsync<Guid>(
            "SELECT actor_user_id FROM platform.outbox_events WHERE aggregate_id = @offerId", new { offerId });

        // jsonb keeps keys in its own order, so the names are compared as a set.
        Assert.Equal(["branchId", "businessId", "catalogItemId", "changedFields", "offerId", "sourceVersion", "status"],
            payload.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal((offerId, branch.BranchId, branch.BusinessId),
            (payload.GetProperty("offerId").GetGuid(), payload.GetProperty("branchId").GetGuid(),
                payload.GetProperty("businessId").GetGuid()));
        Assert.Equal(branch.Owner.UserId, actor);
    }

    [Fact]
    public async Task A_draft_or_paused_offer_s_patch_sends_nothing()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = draft.GetProperty("id").GetGuid();
        var patchedDraft = await PatchedOfferAsync(host, branch.Owner.Token, draft, new { priceAmount = 2299 });
        var paused = await TransitionedAsync(host, branch.Owner.Token,
            await TransitionedAsync(host, branch.Owner.Token, patchedDraft, "publish"), "pause");

        await PatchedOfferAsync(host, branch.Owner.Token, paused, new { priceAmount = 2199 });

        Assert.Equal(["PUBLISHED", "PAUSED"], (await OfferEventsAsync(offerId)).Select(change => change.Status));
    }

    [Fact]
    public async Task A_published_offer_keeps_a_stock_status_through_a_patch()
    {
        // Owner Q8: a published stock-tracked product stays publishable.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);

        var cleared = await PatchOfferAsync(host, branch.Owner.Token, offer, new { stockStatus = (string?)null });

        Assert.Equal(new Dictionary<string, string> { ["stockStatus"] = "required" },
            await FieldErrorsAsync(cleared));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(host, branch.Owner.Token, offer.GetProperty("id").GetGuid()))
            .StatusCode);
    }
}
