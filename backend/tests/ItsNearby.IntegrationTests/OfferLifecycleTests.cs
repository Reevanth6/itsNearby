using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2: publish, pause and DELETE (API-50.8, SM-05; design §8, §13.1; security review S-2, S-4, S-6, S-14;
/// A-11), and a create that publishes at once (API-50.4).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferLifecycleTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task An_owner_publishes_a_draft_once_and_it_sends_OfferingChanged_in_the_same_write()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = draft.GetProperty("id").GetGuid();

        var published = await TransitionedAsync(host, branch.Owner.Token, draft, "publish");
        var again = await TransitionedAsync(host, branch.Owner.Token, published, "publish");

        Assert.Equal(("PUBLISHED", draft.GetProperty("version").GetInt32() + 1),
            (published.GetProperty("status").GetString(), published.GetProperty("version").GetInt32()));
        Assert.NotNull(published.GetProperty("publishedAt").GetString());
        // §8: publishing a PUBLISHED offer answers it as it is and writes nothing.
        Assert.Equal(published.GetProperty("version").GetInt32(), again.GetProperty("version").GetInt32());
        Assert.Equal([("PUBLISHED", "status", published.GetProperty("version").GetInt32())],
            await OfferEventsAsync(offerId));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.v_public_offers WHERE offer_id = @offerId", new { offerId }));
        Assert.Equal(branch.Owner.UserId, await ScalarAsync<Guid>(
            "SELECT updated_by FROM catalog.offers WHERE id = @offerId", new { offerId }));
    }

    [Fact]
    public async Task A_transition_needs_the_version_read_and_a_stranger_gets_404_first()
    {
        // API-01.3 and S-1: 404 before 428 or 412; If-Match names the version read.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var stranger = await ManagedBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));

        foreach (var action in new[] { "publish", "pause", "delete" })
        {
            await AssertProblemAsync(await TransitionAsync(host, stranger.Owner.Token, draft, action,
                sendsVersion: false), HttpStatusCode.NotFound, "not_found");
            await AssertProblemAsync(await TransitionAsync(host, branch.Owner.Token, draft, action,
                sendsVersion: false), HttpStatusCode.PreconditionRequired, "precondition_required");
            await AssertProblemAsync(await TransitionAsync(host, branch.Owner.Token, draft, action, version: 99),
                HttpStatusCode.PreconditionFailed, "version_conflict");
        }
        Assert.Equal("DRAFT", (await OfferAsync(host, branch.Owner.Token, draft.GetProperty("id").GetGuid()))
            .GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_drafts_creator_prepares_offers_but_only_an_owner_publishes_them()
    {
        // S-2: owner_required in errors[]; a create that publishes is refused the same way and creates nothing.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var publishing = await DanceClassAsync(branch.BranchId);
        publishing["publish"] = true;

        var refused = await TransitionAsync(host, branch.Creator.Token, draft, "publish");
        var refusedCreate = await CreateAsync(host, branch.Creator.Token, publishing);

        Assert.Equal(["owner_required"], await PublishErrorsAsync(refused));
        Assert.Equal(["owner_required"], await PublishErrorsAsync(refusedCreate));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
        Assert.Empty(await OfferEventsAsync(draft.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Publishing_names_every_check_that_fails()
    {
        // §8: a stock-tracked product without stock, and an end date that has passed, both in errors[].
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body.Remove("stockStatus");
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = draft.GetProperty("id").GetGuid();
        await ExecuteAsync("UPDATE catalog.offers SET valid_until = now() - interval '1 minute' WHERE id = @offerId",
            new { offerId });
        draft = await OfferAsync(host, branch.Owner.Token, offerId);

        var refused = await TransitionAsync(host, branch.Owner.Token, draft, "publish");

        Assert.Equal(["stock_missing", "valid_until_passed"], await PublishErrorsAsync(refused));
        Assert.Equal("DRAFT", (await OfferAsync(host, branch.Owner.Token, offerId)).GetProperty("status")
            .GetString());
    }

    [Fact]
    public async Task A_create_can_publish_at_once_when_its_checks_pass()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var publishing = await FanAsync(branch.BranchId);
        publishing["publish"] = true;
        var missingStock = await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker");
        missingStock["publish"] = true;
        missingStock.Remove("stockStatus");

        var created = await CreatedOfferAsync(host, branch.Owner.Token, publishing);
        var refused = await CreateAsync(host, branch.Owner.Token, missingStock);

        Assert.Equal("PUBLISHED", created.GetProperty("status").GetString());
        Assert.Equal([("PUBLISHED", "status", 1)], await OfferEventsAsync(created.GetProperty("id").GetGuid()));
        Assert.Equal(["stock_missing"], await PublishErrorsAsync(refused));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
    }

    [Fact]
    public async Task An_expired_offer_is_published_again_only_after_its_price_is_confirmed_since()
    {
        // A-11: price_confirmed_at must be later than expired_at; tests at both sides of the instant.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        var confirmedAt = host.Auth.Clock.UtcNow;
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'EXPIRED', expired_at = @confirmedAt WHERE id = @offerId
            """, new { offerId, confirmedAt });
        offer = await OfferAsync(host, branch.Owner.Token, offerId);

        var atTheSameInstant = await TransitionAsync(host, branch.Owner.Token, offer, "publish");
        host.Auth.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "PRICE" } })).StatusCode);
        var republished = await TransitionedAsync(host, branch.Owner.Token,
            await OfferAsync(host, branch.Owner.Token, offerId), "publish");
        var paused = await TransitionedAsync(host, branch.Owner.Token, republished, "pause");
        // Once published again, the old expiry no longer counts for a later pause and publish.
        var publishedAfterPause = await TransitionedAsync(host, branch.Owner.Token, paused, "publish");

        Assert.Equal(["price_not_recently_confirmed"], await PublishErrorsAsync(atTheSameInstant));
        Assert.Equal("PUBLISHED", publishedAfterPause.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Pause_takes_a_published_offer_down_and_answers_a_paused_one_as_it_is()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = draft.GetProperty("id").GetGuid();

        var notPublished = await TransitionAsync(host, branch.Owner.Token, draft, "pause");
        var published = await TransitionedAsync(host, branch.Owner.Token, draft, "publish");
        var paused = await TransitionedAsync(host, branch.Owner.Token, published, "pause");
        var again = await TransitionedAsync(host, branch.Owner.Token, paused, "pause");

        await AssertProblemAsync(notPublished, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Equal(("PAUSED", paused.GetProperty("version").GetInt32()),
            (again.GetProperty("status").GetString(), again.GetProperty("version").GetInt32()));
        Assert.Equal(["status", "status"], (await OfferEventsAsync(offerId)).Select(change => change.Fields));
        Assert.Equal("PAUSED", (await OfferEventsAsync(offerId))[^1].Status);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.v_public_offers WHERE offer_id = @offerId", new { offerId }));
    }

    [Fact]
    public async Task Delete_removes_an_offer_for_good_and_frees_its_item_and_sku_in_the_branch()
    {
        // §8, S-6: REMOVED, dated and attributed; 404 everywhere after; the unique indexes no longer hold it.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["sku"] = "FAN-1";
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();

        var removed = await TransitionAsync(host, branch.Owner.Token, offer, "delete");
        var read = await GetAsync(host, branch.Owner.Token, offerId);
        var again = await TransitionAsync(host, branch.Owner.Token, offer, "delete", version: 2);
        var recreated = await CreateAsync(host, branch.Owner.Token, body);

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await AssertProblemAsync(read, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(again, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(HttpStatusCode.Created, recreated.StatusCode);
        Assert.Equal("REMOVED", await ScalarAsync<string>(
            "SELECT status FROM catalog.offers WHERE id = @offerId AND removed_at IS NOT NULL", new { offerId }));
        Assert.Equal(branch.Owner.UserId, await ScalarAsync<Guid>(
            "SELECT removed_by FROM catalog.offers WHERE id = @offerId", new { offerId }));
        Assert.Equal([("PUBLISHED", "status", 1), ("REMOVED", "status", 2)], await OfferEventsAsync(offerId));
    }

    [Fact]
    public async Task A_suspended_offer_can_t_be_published_paused_deleted_or_made_again()
    {
        // S-4: the moderation decision's subject stays, and still holds its item in the branch.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'SUSPENDED', suspended_at = now() WHERE id = @offerId
            """, new { offerId });
        offer = await OfferAsync(host, branch.Owner.Token, offerId);

        foreach (var action in new[] { "publish", "pause", "delete" })
            await AssertProblemAsync(await TransitionAsync(host, branch.Owner.Token, offer, action),
                HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        await AssertProblemAsync(await CreateAsync(host, branch.Owner.Token, body), HttpStatusCode.Conflict,
            "conflict");
        Assert.Equal("SUSPENDED", (await OfferAsync(host, branch.Owner.Token, offerId)).GetProperty("status")
            .GetString());
    }

    [Fact]
    public async Task An_orphaned_listing_s_staff_may_pause_and_remove_but_not_publish()
    {
        // S-14: pause and DELETE only take claims down; publish needs a VERIFIED, MANAGED business.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        var published = await TransitionedAsync(host, editor.Token,
            await CreatedOfferAsync(host, editor.Token, await FanAsync(branch.BranchId)), "publish");
        var draft = await CreatedOfferAsync(host, editor.Token,
            await FanAsync(branch.BranchId, name: "Usha fan", brand: "Usha", model: "Striker"));
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @id",
            new { id = branch.BusinessId });

        var publish = await TransitionAsync(host, editor.Token, draft, "publish");
        var pause = await TransitionAsync(host, editor.Token, published, "pause");
        var delete = await TransitionAsync(host, editor.Token, draft, "delete");

        await AssertProblemAsync(publish, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        Assert.Equal(HttpStatusCode.OK, pause.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    /// <summary>The field codes of a refused publish (422 invalid_state_transition), in the order given.</summary>
    private static async Task<List<string>> PublishErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("invalid_state_transition", problem.GetProperty("code").GetString());
        return problem.GetProperty("errors").EnumerateArray()
            .Select(error => error.GetProperty("code").GetString()!).ToList();
    }
}
