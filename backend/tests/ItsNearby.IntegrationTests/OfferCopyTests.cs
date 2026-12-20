using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 5: copy to branches (API-50.11, design §23.12). Each source becomes an independent DRAFT of the same
/// item with no confirmation, SKU or stock (CAT-01); the BOLA matrix (S-1); replays. The refusals are in
/// <see cref="OfferCopyRefusalTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferCopyTests(PostgresFixture database) : OfferCopyTestBase(database)
{
    [Fact]
    public async Task A_copy_makes_drafts_of_the_same_items_without_the_branchs_own_facts()
    {
        // §23.12 items 5 to 9: the item, texts, price, attributes, batches and a validUntil still ahead are copied;
        // the SKU, stock and every confirmation are not; no history, no event, no new item; offerIds order.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fanBody = await FanAsync(branch.BranchId);
        fanBody["sku"] = "FAN-1";
        fanBody["titleOverride"] = "Havells Festiva ceiling fan";
        fanBody["description"] = "Five-year warranty.";
        fanBody["mrpAmount"] = 2999;
        fanBody["validUntil"] = DateTimeOffset.UtcNow.AddDays(30).ToString("O");
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, fanBody);
        var classBody = await DanceClassAsync(branch.BranchId);
        classBody["attributes"] = new { age_group = "AGE_5_TO_12", mode = "GROUP" };
        classBody["batches"] = new[] { new { days = new[] { "SAT" }, startTime = "17:00", endTime = "18:00" } };
        var danceClass = await CreatedOfferAsync(host, branch.Creator.Token, classBody);
        var items = await ItemCountAsync(branch.BusinessId);

        var response = await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(danceClass), IdOf(fan)));

        var copies = (await CreatedAsync(response)).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([ItemOf(danceClass), ItemOf(fan)], copies.Select(ItemOf));
        var (classCopy, fanCopy) = (copies[0], copies[1]);
        Assert.All(copies, copy => Assert.Equal(("DRAFT", sibling), (copy.GetProperty("status").GetString(),
            copy.GetProperty("branchId").GetGuid())));
        Assert.All(copies, copy => Assert.Equal(JsonValueKind.Null,
            copy.GetProperty("price").GetProperty("confirmedAt").ValueKind));
        Assert.Equal(JsonValueKind.Null, fanCopy.GetProperty("sku").ValueKind);
        Assert.Equal(JsonValueKind.Null, fanCopy.GetProperty("stock").GetProperty("status").ValueKind);
        Assert.Equal(JsonValueKind.Null, fanCopy.GetProperty("stock").GetProperty("confirmedAt").ValueKind);
        foreach (var field in new[] { "titleOverride", "description", "validUntil" })
            Assert.Equal(fan.GetProperty(field).GetRawText(), fanCopy.GetProperty(field).GetRawText());
        Assert.Equal((2499m, 2999m), (fanCopy.GetProperty("price").GetProperty("amount").GetDecimal(),
            fanCopy.GetProperty("price").GetProperty("mrp").GetDecimal()));
        foreach (var field in new[] { "attributes", "batches" })
            Assert.Equal(danceClass.GetProperty(field).GetRawText(), classCopy.GetProperty(field).GetRawText());
        Assert.Equal("month", classCopy.GetProperty("price").GetProperty("unit").GetString());
        Assert.Equal(JsonValueKind.Null,
            classCopy.GetProperty("serviceDetails").GetProperty("confirmedAt").ValueKind);
        await AssertNothingRecordedAsync(copies.Select(IdOf).ToArray(), branch.Creator.UserId);
        Assert.Equal(items, await ItemCountAsync(branch.BusinessId));
    }

    [Fact]
    public async Task An_expired_source_becomes_a_draft_without_its_past_end()
    {
        // §23.12 item 6: DRAFT, PUBLISHED, PAUSED and EXPIRED sources may be copied; a validUntil already past is not.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'EXPIRED', valid_until = now() - interval '1 day', expired_at = now()
            WHERE id = @id
            """, new { id = IdOf(fan) });

        var copy = await SingleCopyAsync(await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(fan))));

        Assert.Equal("DRAFT", copy.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, copy.GetProperty("validUntil").ValueKind);
    }

    [Fact]
    public async Task Strangers_and_other_businesses_get_404_with_or_without_a_key()
    {
        // S-1, API-04.2: the first check runs before the Idempotency-Key and the body's shape.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var other = await DraftBranchAsync(host);
        var stranger = await host.SignInAsUserAsync();
        var body = CopyBody(branch.BranchId, sibling, IdOf(fan));

        foreach (var key in new[] { null, "" })
        {
            await AssertNotFoundAsync(await CopyOffersAsync(host, stranger.Token, body, key));
            await AssertNotFoundAsync(await CopyOffersAsync(host, branch.Creator.Token,
                CopyBody(branch.BranchId, other.BranchId, IdOf(fan)), key));
            await AssertNotFoundAsync(await CopyOffersAsync(host, branch.Creator.Token,
                CopyBody(Guid.CreateVersion7(), sibling, IdOf(fan)), key));
        }
        // An unknown branch with a body of the wrong shape: still the 404, never the 400.
        await AssertNotFoundAsync(await CopyOffersAsync(host, branch.Creator.Token,
            new { fromBranchId = other.BranchId, offerIds = "all" }));
        await AssertNotFoundAsync(await CopyOffersAsync(host, branch.Creator.Token,
            new { toBranchId = Guid.CreateVersion7() }, key: ""));
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_role_in_two_businesses_does_not_copy_across_them()
    {
        // §23.12 item 2: both branches must be of one business, checked first, with or without a key.
        await using var host = Host();
        var (here, hereSibling) = await ManagedPairAsync(host);
        var (there, _) = await ManagedPairAsync(host);
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", here.BusinessIdText, null);
        await GrantAsync(owner.UserId, "OWNER", there.BusinessIdText, null);
        var fan = await CreatedOfferAsync(host, owner.Token, await FanAsync(here.BranchId));

        foreach (var key in new[] { null, "" })
            await AssertNotFoundAsync(await CopyOffersAsync(host, owner.Token,
                CopyBody(here.BranchId, there.BranchId, IdOf(fan)), key));
        Assert.Single((await CreatedAsync(await CopyOffersAsync(host, owner.Token,
            CopyBody(here.BranchId, hereSibling, IdOf(fan))))).GetProperty("items").EnumerateArray());
        Assert.Equal(0, await OfferCountAsync(there.BranchId));
    }

    [Fact]
    public async Task A_branch_role_copies_only_between_branches_it_holds()
    {
        // S-1: a BRANCH_MANAGER of one branch can't reach its sibling; a CATALOG_EDITOR of both can.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", branch.BusinessIdText, branch.BranchId);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, sibling);

        await AssertNotFoundAsync(await CopyOffersAsync(host, manager.Token,
            CopyBody(branch.BranchId, sibling, IdOf(fan))));
        await AssertNotFoundAsync(await CopyOffersAsync(host, manager.Token,
            CopyBody(sibling, branch.BranchId, IdOf(fan))));
        var copy = await SingleCopyAsync(await CopyOffersAsync(host, editor.Token,
            CopyBody(branch.BranchId, sibling, IdOf(fan))));
        await AssertNothingRecordedAsync([IdOf(copy)], editor.UserId);
    }

    [Fact]
    public async Task An_offer_that_is_not_of_the_source_branch_ends_the_whole_copy()
    {
        // §23.12 item 4.1: a sibling's offer, one filed under another business, or none at all: 404, nothing written.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var third = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var thirdsFan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(third, "Usha fan",
            brand: "Usha"));
        var misfiled = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId,
            "Orient fan", brand: "Orient"));
        var other = await DraftBranchAsync(host);
        await ExecuteAsync("UPDATE catalog.offers SET business_id = @other WHERE id = @id",
            new { other = other.BusinessId, id = IdOf(misfiled) });

        foreach (var stray in new[] { IdOf(thirdsFan), IdOf(misfiled), Guid.CreateVersion7() })
            await AssertNotFoundAsync(await CopyOffersAsync(host, branch.Creator.Token,
                CopyBody(branch.BranchId, sibling, IdOf(fan), stray)));
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_replay_gets_the_stored_answer_and_a_new_key_finds_the_copies_made()
    {
        // API-03, §23.12 item 9: the same key answers the stored body and writes nothing; a retry with a new key
        // after a lost answer is 409 for every offer, never a duplicate.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var body = CopyBody(branch.BranchId, sibling, IdOf(fan));
        var key = Guid.NewGuid().ToString();

        var first = await CopyOffersAsync(host, branch.Creator.Token, body, key);
        var replay = await CopyOffersAsync(host, branch.Creator.Token, body, key);
        var retry = await CopyOffersAsync(host, branch.Creator.Token, body);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (first.StatusCode, replay.StatusCode));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(await first.Content.ReadAsStringAsync()),
            JsonNode.Parse(await replay.Content.ReadAsStringAsync())));
        Assert.False(replay.Headers.Contains("Location") || replay.Headers.ETag is not null);
        Assert.Equal(new Dictionary<string, string> { ["offerIds[0]"] = "already_offered" },
            await ProblemErrorsAsync(retry, HttpStatusCode.Conflict, "conflict"));
        Assert.Equal(1, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_replay_after_the_role_is_revoked_is_404()
    {
        // S-1, security code review C-21: the first check runs before the Idempotency-Key, so a stored 201 (the drafts'
        // provider DTOs) is never replayed to an editor who has since lost the role.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, sibling);
        var body = CopyBody(branch.BranchId, sibling, IdOf(fan));
        var key = Guid.NewGuid().ToString();
        var copy = await SingleCopyAsync(await CopyOffersAsync(host, editor.Token, body, key));
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @id",
            new { id = editor.UserId });

        var replay = await CopyOffersAsync(host, editor.Token, body, key);
        var answer = await replay.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, replay.StatusCode);
        Assert.DoesNotContain(IdOf(copy).ToString(), answer);
        Assert.DoesNotContain(IdOf(fan).ToString(), answer);
    }

    [Fact]
    public async Task A_role_holder_copies_only_for_a_verified_managed_business()
    {
        // S-14: a business that is no longer MANAGED takes no copy from its OWNER; nothing is written.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @id",
            new { id = branch.BusinessId });

        await AssertProblemAsync(await CopyOffersAsync(host, branch.Owner.Token,
                CopyBody(branch.BranchId, sibling, IdOf(fan))), HttpStatusCode.UnprocessableEntity,
            "business_unmanaged");
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_published_copy_that_was_never_confirmed_reads_unconfirmed_until_confirmed()
    {
        // §23.12 item 7: no confirmation is copied, so a published copy's price is UNKNOWN to the provider (and listed
        // by freshness=STALE_PRICE) and STALE with no confirmedAt to the public, until its first confirmation, whose
        // history row is RECONFIRMED: a copy's history has no SET row.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        await MakePublicAsync(branch.BusinessId, sibling);
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var copy = await SingleCopyAsync(await CopyOffersAsync(host, branch.Owner.Token,
            CopyBody(branch.BranchId, sibling, IdOf(fan))));
        var stock = await ConfirmAsync(host, branch.Owner.Token, IdOf(copy),
            new { fields = new[] { "STOCK" }, stockStatus = "IN_STOCK" });
        Assert.Equal(HttpStatusCode.OK, stock.StatusCode);
        var published = await TransitionedAsync(host, branch.Owner.Token, await OfferAsync(host, branch.Owner.Token,
            IdOf(copy)), "publish");

        Assert.Equal("UNKNOWN", published.GetProperty("price").GetProperty("freshness").GetString());
        var stale = await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/branches/{sibling}/offers?freshness=STALE_PRICE", branch.Owner.Token);
        Assert.Contains(IdOf(copy), (await ProviderApiTestHost.JsonAsync(stale)).GetProperty("items")
            .EnumerateArray().Select(IdOf));
        var publicPrice = await PublicPriceAsync(host, IdOf(copy));
        Assert.Equal(("STALE", JsonValueKind.Null), (publicPrice.GetProperty("freshness").GetString(),
            publicPrice.GetProperty("confirmedAt").ValueKind));
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(host, branch.Owner.Token, IdOf(copy),
            new { fields = new[] { "PRICE" } })).StatusCode);
        Assert.Equal("RECONFIRMED", await ScalarAsync<string>(
            "SELECT string_agg(change_kind, ',') FROM catalog.offer_price_history WHERE offer_id = @id",
            new { id = IdOf(copy) }));
        Assert.Equal("FRESH", (await PublicPriceAsync(host, IdOf(copy))).GetProperty("freshness").GetString());
    }

    private static async Task<JsonElement> PublicPriceAsync(ProviderApiTestHost host, Guid offerId)
    {
        var response = await host.Auth.Client.GetAsync($"/v1/offers/{offerId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("price");
    }
}
