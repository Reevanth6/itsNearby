using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 5: what a copy refuses (API-50.11, design §23.12 items 2 and 4), in order: the body's shape (400), a
/// suspended or removed source (422), a rule a create would refuse today (422), an item the target offers (409), the
/// target's limit (422). The first class that fails answers, naming all its offers, and nothing is written.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferCopyRefusalTests(PostgresFixture database) : OfferCopyTestBase(database)
{
    [Fact]
    public async Task A_body_of_the_wrong_shape_is_400_for_one_who_may_copy()
    {
        // §23.12 item 2.4: ids distinct as parsed values, 1 to Catalog:MaxOffersPerCopy, two different branches.
        await using var host = Host(new Dictionary<string, string?> { ["Catalog:MaxOffersPerCopy"] = "2" });
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = IdOf(await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId)));
        async Task<Dictionary<string, string>> Refused(object body) =>
            await FieldErrorsAsync(await CopyOffersAsync(host, branch.Creator.Token, body));
        var spellings = new[] { fan.ToString(), fan.ToString("B").ToUpperInvariant() };

        Assert.Equal(new Dictionary<string, string> { ["offerIds[1]"] = "duplicate" },
            await Refused(new { fromBranchId = branch.BranchId, toBranchId = sibling, offerIds = spellings }));
        Assert.Equal(new Dictionary<string, string> { ["offerIds"] = "too_many" },
            await Refused(CopyBody(branch.BranchId, sibling, fan, Guid.NewGuid(), Guid.NewGuid())));
        Assert.Equal(new Dictionary<string, string> { ["toBranchId"] = "same_branch" },
            await Refused(CopyBody(branch.BranchId, branch.BranchId, fan)));
        Assert.Equal(new Dictionary<string, string> { ["toBranchId"] = "required", ["offerIds"] = "required" },
            await Refused(new { fromBranchId = branch.BranchId, offerIds = Array.Empty<Guid>() }));
        Assert.Equal(new Dictionary<string, string>
        {
            ["fromBranchId"] = "invalid", ["toBranchId"] = "required", ["offerIds"] = "invalid"
        },
            await Refused(new { fromBranchId = 7, toBranchId = (Guid?)null, offerIds = "all" }));
        Assert.Equal(new Dictionary<string, string> { ["offerIds[0]"] = "invalid" },
            await Refused(new { fromBranchId = branch.BranchId, toBranchId = sibling, offerIds = new[] { "x" } }));
        Assert.Equal(new Dictionary<string, string> { [""] = "invalid" }, await Refused(new[] { fan }));
        Assert.Equal(new Dictionary<string, string> { ["offerIds"] = "required" },
            await Refused(new { fromBranchId = branch.BranchId, toBranchId = sibling }));
        Assert.Equal(new Dictionary<string, string> { ["offerIds"] = "required" },
            await Refused(new { fromBranchId = branch.BranchId, toBranchId = sibling, offerIds = (Guid[]?)null }));
        // S-11: a body over 64 KiB is refused unread, after the first check passed for want of a branch id.
        await AssertProblemAsync(await CopyOffersAsync(host, branch.Creator.Token,
            new { fromBranchId = branch.BranchId, padding = new string('x', 70 * 1024) }),
            HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task Suspended_and_removed_sources_are_named_before_any_other_refusal()
    {
        // S-4, §23.12 item 4.2: 422 invalid_state_transition naming each, ahead of a conflict on another source.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var suspended = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var removed = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId, "Usha fan",
            brand: "Usha"));
        var offered = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId,
            "Orient fan", brand: "Orient"));
        await CreatedOfferAsync(host, branch.Creator.Token, new Dictionary<string, object?>
        {
            ["branchId"] = sibling, ["catalogItemId"] = ItemOf(offered), ["priceType"] = "FIXED",
            ["priceAmount"] = 1999
        });
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'SUSPENDED', suspended_at = now() WHERE id = @suspended;
            UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() WHERE id = @removed;
            """, new { suspended = IdOf(suspended), removed = IdOf(removed) });

        var response = await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(offered), IdOf(suspended), IdOf(removed)));

        Assert.Equal(new Dictionary<string, string>
        {
            ["offerIds[1]"] = "source_suspended", ["offerIds[2]"] = "source_removed"
        }, await ProblemErrorsAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_state_transition"));
        Assert.Equal(1, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_source_a_create_would_refuse_today_is_named_and_nothing_is_copied()
    {
        // Architect finding 1: a rule changed after the source was written. Batches a fan's category no longer
        // allows, an item whose category is now directory-only, an item no longer active: each named.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var batched = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var directory = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId,
            "Usha fan", brand: "Usha"));
        var inactive = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId,
            "Orient fan", brand: "Orient"));
        var fine = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId,
            "Bajaj fan", brand: "Bajaj"));
        var directoryCategory = await ScalarAsync<Guid>("""
            SELECT category_id FROM taxonomy.category_profiles WHERE is_directory_only ORDER BY category_id LIMIT 1
            """);
        await ExecuteAsync("""
            UPDATE catalog.offers
            SET batches = '[{"days":["MON"],"startTime":"10:00","endTime":"11:00"}]'::jsonb WHERE id = @batched;
            UPDATE catalog.catalog_items SET category_id = @directoryCategory WHERE id = @directoryItem;
            UPDATE catalog.catalog_items SET is_active = false WHERE id = @inactiveItem;
            """, new
        {
            batched = IdOf(batched), directoryCategory, directoryItem = ItemOf(directory),
            inactiveItem = ItemOf(inactive)
        });

        var response = await CopyOffersAsync(host, branch.Creator.Token, CopyBody(branch.BranchId, sibling,
            IdOf(fine), IdOf(batched), IdOf(directory), IdOf(inactive)));

        Assert.Equal(new Dictionary<string, string>
        {
            ["offerIds[1].batches"] = "batches_not_allowed", ["offerIds[2]"] = "category_directory_only",
            ["offerIds[3]"] = "item_not_available"
        }, await ProblemErrorsAsync(response, HttpStatusCode.UnprocessableEntity, "validation_failed"));
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task Items_the_target_already_offers_are_named_and_a_removed_offer_does_not_count()
    {
        // §23.12 item 4.4: 409 naming each; ux_offer_branch_item_active leaves REMOVED offers out.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var usha = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId, "Usha fan",
            brand: "Usha"));
        var first = await SingleCopyAsync(await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(fan))));

        var response = await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(usha), IdOf(fan)));
        Assert.Equal(new Dictionary<string, string> { ["offerIds[1]"] = "already_offered" },
            await ProblemErrorsAsync(response, HttpStatusCode.Conflict, "conflict"));
        Assert.Equal(1, await OfferCountAsync(sibling));

        await ExecuteAsync("UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() WHERE id = @id",
            new { id = IdOf(first) });
        Assert.Equal(2, (await CreatedAsync(await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, IdOf(usha), IdOf(fan))))).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task The_target_branch_limit_counts_every_copy()
    {
        // ENT-01, §23.12 item 4.5: count + n > Catalog:MaxOffersPerBranch is 422, nothing written; at the limit, 201.
        await using var host = Host(new Dictionary<string, string?>
        {
            ["Catalog:MaxOffersPerBranch"] = "3", ["Catalog:MaxOffersPerCopy"] = "3"
        });
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var sources = new List<Guid>();
        foreach (var brand in new[] { "Havells", "Usha", "Orient" })
            sources.Add(IdOf(await CreatedOfferAsync(host, branch.Creator.Token,
                await FanAsync(branch.BranchId, $"{brand} fan", brand: brand))));
        await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(sibling, "Bajaj fan", brand: "Bajaj"));

        await AssertProblemAsync(await CopyOffersAsync(host, branch.Creator.Token,
                CopyBody(branch.BranchId, sibling, [.. sources])), HttpStatusCode.UnprocessableEntity,
            "offer_limit_reached");
        Assert.Equal(1, await OfferCountAsync(sibling));
        Assert.Equal(2, (await CreatedAsync(await CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, sources[0], sources[1])))).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task A_source_with_contact_details_in_its_text_is_refused_without_echoing_them()
    {
        // DEC-032, S-3, security code review C-22: a source written before the rule (or by SQL) has a phone number in
        // Kannada digits; the copy runs create's text rules, names the field, and the number is nowhere in the answer.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("UPDATE catalog.offers SET description = @description WHERE id = @id",
            new { description = "Ask ೯೮೪೫೦೧೨೩೪೫ for a discount", id = IdOf(fan) });

        var response = await CopyOffersAsync(host, branch.Creator.Token, CopyBody(branch.BranchId, sibling, IdOf(fan)));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(new Dictionary<string, string> { ["offerIds[0].description"] = "contact_details_not_allowed" },
            await ProblemErrorsAsync(response, HttpStatusCode.UnprocessableEntity, "validation_failed"));
        Assert.DoesNotContain("೯೮೪೫", body);
        Assert.Equal(0, await OfferCountAsync(sibling));
    }
}
