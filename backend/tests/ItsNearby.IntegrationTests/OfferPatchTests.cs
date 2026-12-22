using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1: a draft offer patched and a branch's offers listed (API-50.3, API-50.5; design §4, §5, §7,
/// §9.2–§9.4; CAT-01, CAT-06; S-11).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferPatchTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task A_patch_needs_the_version_read_and_moves_it_once()
    {
        // API-01.3, lesson "one request moves a row's version once": one UPDATE for values and confirmations.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var path = $"{Offers}/{offer.GetProperty("id").GetGuid()}";

        var withoutVersion = await host.SendAsync(HttpMethod.Patch, path, branch.Creator.Token, new { sku = "A" });
        var versionZero = await PatchOfferAsync(host, branch.Creator.Token, offer, new { sku = "A" }, version: 0);
        var stale = await PatchOfferAsync(host, branch.Creator.Token, offer, new { sku = "A" }, version: 99);
        var patched = await PatchOfferAsync(host, branch.Creator.Token, offer, new { priceAmount = 2299 });

        await AssertProblemAsync(withoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(versionZero, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var after = await ProviderApiTestHost.JsonAsync(patched);
        Assert.Equal(offer.GetProperty("version").GetInt32() + 1, after.GetProperty("version").GetInt32());
        Assert.Equal($"\"{after.GetProperty("version").GetInt32()}\"", patched.Headers.ETag!.Tag);
        Assert.Equal(2299m, after.GetProperty("price").GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Only_the_facts_a_patch_states_are_confirmed_and_the_price_history_says_how()
    {
        // CAT-06, design §4, §7: a title or SKU touches no confirmation; a price sent again is RECONFIRMED.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        await ExecuteAsync("""
            UPDATE catalog.offers SET price_confirmed_at = now() - interval '40 days',
              stock_confirmed_at = now() - interval '7 days' WHERE id = @offerId
            """, new { offerId });
        offer = await OfferAsync(host, branch.Creator.Token, offerId);

        var renamed = await PatchedOfferAsync(host, branch.Creator.Token, offer,
            new { titleOverride = "Festiva fan", sku = "F-1" });
        host.Auth.Clock.Advance(TimeSpan.FromSeconds(1)); // the test host's clock moves only when told
        var reconfirmed = await PatchedOfferAsync(host, branch.Creator.Token, renamed, new { priceAmount = 2499 });
        host.Auth.Clock.Advance(TimeSpan.FromSeconds(1));
        var changed = await PatchedOfferAsync(host, branch.Creator.Token, reconfirmed,
            new { priceType = "STARTING_AT", priceMaxAmount = 2999, stockQuantity = 3 });

        Assert.Equal(("AGING", "STALE"), (renamed.GetProperty("price").GetProperty("freshness").GetString(),
            renamed.GetProperty("stock").GetProperty("freshness").GetString()));
        Assert.Equal("Festiva fan", renamed.GetProperty("title").GetString());
        Assert.Equal(("FRESH", "STALE"), (reconfirmed.GetProperty("price").GetProperty("freshness").GetString(),
            reconfirmed.GetProperty("stock").GetProperty("freshness").GetString()));
        Assert.Equal("FRESH", changed.GetProperty("stock").GetProperty("freshness").GetString());
        Assert.Equal(["SET", "RECONFIRMED", "CHANGED"], await HistoryAsync(offerId));
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_stock_confirmations WHERE offer_id = @offerId", new { offerId }));
    }

    [Fact]
    public async Task A_null_clears_an_optional_field_and_a_price_is_checked_as_a_whole()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["sku"] = "F-1";
        body["validUntil"] = DateTimeOffset.UtcNow.AddDays(30);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, body);

        var kept = await PatchedOfferAsync(host, branch.Creator.Token, offer, new { titleOverride = "Festiva" });
        var cleared = await PatchedOfferAsync(host, branch.Creator.Token, kept,
            new Dictionary<string, object?> { ["sku"] = null, ["validUntil"] = null, ["stockStatus"] = null });
        var toQuote = await PatchOfferAsync(host, branch.Creator.Token, cleared, new { priceType = "QUOTE" });
        var quoted = await PatchedOfferAsync(host, branch.Creator.Token, cleared,
            new Dictionary<string, object?> { ["priceType"] = "QUOTE", ["priceAmount"] = null });

        Assert.Equal(offer.GetProperty("validUntil").GetDateTimeOffset(),
            kept.GetProperty("validUntil").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("sku").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("validUntil").ValueKind);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("stock").GetProperty("status").ValueKind);
        Assert.Equal("price_forbidden_for_quote", (await FieldErrorsAsync(toQuote))["priceAmount"]);
        Assert.Equal(JsonValueKind.Null, quoted.GetProperty("price").GetProperty("amount").ValueKind);
    }

    [Fact]
    public async Task Changing_what_identifies_the_item_points_the_offer_at_another_and_renames_no_other_branch()
    {
        // CAT-01 AC, design §9.4: items are never changed by an offer write; the kind can't change.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var here = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var there = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(sibling));
        var other = await CreatedOfferAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));

        var moved = await PatchedOfferAsync(host, branch.Creator.Token, here, new
        {
            newItem = new { model = "Festiva 900", name = "Havells Festiva 900", kind = "PRODUCT" },
            titleOverride = "Fan 900"
        });
        var kind = await PatchOfferAsync(host, branch.Creator.Token, moved, new { newItem = new { kind = "SERVICE" } });
        var clash = await PatchOfferAsync(host, branch.Creator.Token, moved,
            new { catalogItemId = other.GetProperty("catalogItemId").GetGuid() });
        var renamed = await PatchedOfferAsync(host, branch.Creator.Token, moved,
            new { newItem = new { name = "Havells 900 fan" } });

        Assert.NotEqual(here.GetProperty("catalogItemId").GetGuid(), moved.GetProperty("catalogItemId").GetGuid());
        Assert.Equal(("Festiva 900", "Fan 900"), (moved.GetProperty("model").GetString(),
            moved.GetProperty("title").GetString()));
        Assert.Equal("read_only", (await FieldErrorsAsync(kind))["newItem.kind"]);
        await AssertProblemAsync(clash, HttpStatusCode.Conflict, "conflict");
        Assert.Equal("Havells 900 fan", renamed.GetProperty("titleOverride").GetString());
        Assert.Equal(moved.GetProperty("catalogItemId").GetGuid(), renamed.GetProperty("catalogItemId").GetGuid());
        Assert.Equal("Havells ceiling fan", (await OfferAsync(host, branch.Creator.Token,
            there.GetProperty("id").GetGuid())).GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_new_identity_takes_no_barcode_and_the_same_identity_keeps_its_item()
    {
        // Security ST-053 S-115, design §9.4: a GTIN names one product, so a changed brand or model makes an item
        // without one; the old item keeps its own, and an unchanged identity finds the item it had.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        ((Dictionary<string, object?>)body["newItem"]!)["gtin"] = "8901234567890";
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, body);

        var same = await PatchedOfferAsync(host, branch.Creator.Token, fan,
            new { newItem = new { brand = fan.GetProperty("brand").GetString() }, titleOverride = "Fan" });
        var moved = await PatchedOfferAsync(host, branch.Creator.Token, same,
            new { newItem = new { brand = "Usha" }, titleOverride = "Fan" });

        Assert.Equal(fan.GetProperty("catalogItemId").GetGuid(), same.GetProperty("catalogItemId").GetGuid());
        Assert.Equal("8901234567890", same.GetProperty("gtin").GetString());
        Assert.NotEqual(fan.GetProperty("catalogItemId").GetGuid(), moved.GetProperty("catalogItemId").GetGuid());
        Assert.Equal(JsonValueKind.Null, moved.GetProperty("gtin").ValueKind);
        Assert.Equal("8901234567890", await ScalarAsync<string>(
            "SELECT gtin FROM catalog.catalog_items WHERE id = @id",
            new { id = fan.GetProperty("catalogItemId").GetGuid() }));
    }

    [Fact]
    public async Task A_patch_to_another_kind_of_item_or_a_second_item_is_refused()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var dance = await CreatedOfferAsync(host, branch.Creator.Token, await DanceClassAsync(branch.BranchId));

        var toService = await PatchOfferAsync(host, branch.Creator.Token, fan,
            new { catalogItemId = dance.GetProperty("catalogItemId").GetGuid() });
        var both = await PatchOfferAsync(host, branch.Creator.Token, fan,
            new { catalogItemId = dance.GetProperty("catalogItemId").GetGuid(), newItem = new { name = "Fan" } });

        Assert.Equal("kind_not_allowed", (await FieldErrorsAsync(toService))["catalogItemId"]);
        Assert.Equal("only_one", (await FieldErrorsAsync(both))["newItem"]);
    }

    [Fact]
    public async Task A_suspended_offer_is_moderation_s_and_a_removed_offer_is_gone()
    {
        // Design §9.3: SUSPENDED is moderation's; a PUBLISHED, PAUSED or EXPIRED offer is edited (slice 2).
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();

        async Task<HttpResponseMessage> PatchInStatusAsync(string status)
        {
            await ExecuteAsync("UPDATE catalog.offers SET status = @status WHERE id = @offerId",
                new { status, offerId });
            return await PatchOfferAsync(host, branch.Creator.Token, offer, new { sku = "S-1" },
                version: await ScalarAsync<int>("SELECT version FROM catalog.offers WHERE id = @offerId",
                    new { offerId }));
        }

        await AssertProblemAsync(await PatchInStatusAsync("SUSPENDED"), HttpStatusCode.UnprocessableEntity,
            "invalid_state_transition");
        foreach (var editable in new[] { "PUBLISHED", "PAUSED", "EXPIRED" })
            Assert.Equal(HttpStatusCode.OK, (await PatchInStatusAsync(editable)).StatusCode);
        await AssertProblemAsync(await PatchInStatusAsync("REMOVED"), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_bad_patch_names_its_fields_and_a_large_one_is_refused()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));

        var errors = await FieldErrorsAsync(await PatchOfferAsync(host, branch.Creator.Token, offer,
            new { branchId = Guid.NewGuid(), description = "WhatsApp wa.me/9845012345", priceMinHours = 2 }));
        var badField = await FieldErrorsAsync(await PatchOfferAsync(host, branch.Creator.Token, offer,
            new { priceAmount = "a lot" }));
        var large = await PatchOfferAsync(host, branch.Creator.Token, offer,
            new { description = new string('d', 70 * 1024) });

        Assert.Equal(new Dictionary<string, string>
        {
            ["branchId"] = "read_only"
        }, errors);
        Assert.Equal("invalid", badField["priceAmount"]);
        await AssertProblemAsync(large, HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        Assert.Equal("min_hours_hourly_only", (await FieldErrorsAsync(await PatchOfferAsync(host,
            branch.Creator.Token, offer, new { priceMinHours = 2 })))["priceMinHours"]);
    }

    [Fact]
    public async Task A_class_keeps_its_batches_until_a_patch_sends_new_ones_or_none()
    {
        // 08 G-3: batches are checked when sent; null clears them; a patch that doesn't send them keeps them.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await DanceClassAsync(branch.BranchId);
        body["batches"] = new[] { new { days = new[] { "SUN" }, startTime = "09:00", endTime = "10:00" } };
        var dance = await CreatedOfferAsync(host, branch.Creator.Token, body);

        var kept = await PatchedOfferAsync(host, branch.Creator.Token, dance, new Dictionary<string, object?>
        {
            ["priceType"] = "HOURLY", ["priceUnit"] = null, ["priceUnitKn"] = null, ["priceMinHours"] = 2
        });
        var bad = await PatchOfferAsync(host, branch.Creator.Token, kept, new { batches = new[] { new { } } });
        var cleared = await PatchedOfferAsync(host, branch.Creator.Token, kept,
            new Dictionary<string, object?> { ["batches"] = null });

        Assert.Single(kept.GetProperty("batches").EnumerateArray());
        Assert.Equal(2, kept.GetProperty("price").GetProperty("minHours").GetInt32());
        Assert.Equal("required", (await FieldErrorsAsync(bad))["batches[0].days"]);
        Assert.Empty(cleared.GetProperty("batches").EnumerateArray());
    }

    [Fact]
    public async Task A_branch_lists_its_offers_newest_first_page_by_page_and_filtered()
    {
        // Design §9.2, S-11: q matches title, brand, model or SKU, with % matching only a percent sign.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var fan = await FanAsync(branch.BranchId);
        fan["titleOverride"] = "Fan, 50% off";
        var first = await CreatedOfferAsync(host, branch.Creator.Token, fan);
        var second = await CreatedOfferAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var third = await CreatedOfferAsync(host, branch.Creator.Token, await DanceClassAsync(branch.BranchId));
        await ExecuteAsync("UPDATE catalog.offers SET status = 'PAUSED' WHERE id = @id",
            new { id = second.GetProperty("id").GetGuid() });
        var list = $"/v1/provider/branches/{branch.BranchId}/offers";

        var page = await ListAsync(host, branch.Creator.Token, $"{list}?limit=2");
        var next = await ListAsync(host, branch.Creator.Token,
            $"{list}?limit=2&cursor={page.GetProperty("nextCursor").GetString()}");
        var paused = await ListAsync(host, branch.Creator.Token, $"{list}?status=PAUSED");
        var percent = await ListAsync(host, branch.Creator.Token, $"{list}?q=%25");
        var byModel = await ListAsync(host, branch.Creator.Token, $"{list}?q=hs%20900");
        var badCursor = await host.SendAsync(HttpMethod.Get, $"{list}?cursor=abc", branch.Creator.Token);
        var badFilter = await host.SendAsync(HttpMethod.Get, $"{list}?status=REMOVED", branch.Creator.Token);

        Assert.Equal([Id(third), Id(second)], Ids(page));
        Assert.Equal([Id(first)], Ids(next));
        Assert.Equal(JsonValueKind.Null, next.GetProperty("nextCursor").ValueKind);
        Assert.Equal([Id(second)], Ids(paused));
        Assert.Equal([Id(first)], Ids(percent));
        Assert.Equal([Id(second)], Ids(byModel));
        await AssertProblemAsync(badCursor, HttpStatusCode.BadRequest, "invalid_cursor");
        await AssertProblemAsync(badFilter, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task The_freshness_filter_lists_what_the_provider_should_reconfirm()
    {
        // Design §9.2: STALE_PRICE is a price not FRESH (AGING, STALE, UNKNOWN, EXPIRED); STALE_STOCK tracked stock.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var fresh = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var oldPrice = await CreatedOfferAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var expired = await CreatedOfferAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker"));
        var service = await CreatedOfferAsync(host, branch.Creator.Token, await DanceClassAsync(branch.BranchId));
        await ExecuteAsync("""
            UPDATE catalog.offers SET price_confirmed_at = now() - interval '45 days' WHERE id = @old;
            UPDATE catalog.offers SET valid_until = now() - interval '1 minute' WHERE id = @expired;
            UPDATE catalog.offers SET stock_confirmed_at = now() - interval '100 hours' WHERE id = @old;
            """, new { old = Id(oldPrice), expired = Id(expired) });
        var list = $"/v1/provider/branches/{branch.BranchId}/offers";

        var stalePrice = await ListAsync(host, branch.Creator.Token, $"{list}?freshness=STALE_PRICE&limit=1");
        var stalePrices = await ListAsync(host, branch.Creator.Token, $"{list}?freshness=STALE_PRICE");
        var staleStock = await ListAsync(host, branch.Creator.Token, $"{list}?freshness=STALE_STOCK");
        var expiredOffer = await OfferAsync(host, branch.Creator.Token, Id(expired));

        Assert.Equal([Id(expired)], Ids(stalePrice));
        Assert.Equal(Id(expired).ToString(), stalePrice.GetProperty("nextCursor").GetString());
        Assert.Equal([Id(expired), Id(oldPrice)], Ids(stalePrices));
        Assert.Equal([Id(expired), Id(oldPrice)], Ids(staleStock));
        Assert.Equal(("EXPIRED", "EXPIRED"), (expiredOffer.GetProperty("price").GetProperty("freshness").GetString(),
            expiredOffer.GetProperty("stock").GetProperty("freshness").GetString()));
        Assert.DoesNotContain(Id(fresh), Ids(stalePrices));
        Assert.DoesNotContain(Id(service), Ids(staleStock));
    }

    private static Guid Id(JsonElement offer) => offer.GetProperty("id").GetGuid();

    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(Id).ToList();

    private static async Task<JsonElement> ListAsync(ProviderApiTestHost host, string token, string path)
    {
        var response = await host.SendAsync(HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    private async Task<List<string>> HistoryAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await Dapper.SqlMapper.QueryAsync<string>(connection, """
            SELECT change_kind FROM catalog.offer_price_history WHERE offer_id = @offerId ORDER BY occurred_at
            """, new { offerId })).ToList();
    }
}
