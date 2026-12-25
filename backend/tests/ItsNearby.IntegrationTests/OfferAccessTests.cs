using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slices 1 and 2: who may write offers (design §10, 03 §4.5, API-04.2; security review S-1, S-2, S-13,
/// S-14), the BOLA matrix, and the per-user write limit (03 §4.3, S-5).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferAccessTests(PostgresFixture database) : OfferApiTestBase(database)
{
    /// <summary>Every offer endpoint, as a stranger would call it (S-1, the matrix of §10).</summary>
    private static async Task<List<HttpResponseMessage>> EveryEndpointAsync(ProviderApiTestHost host, string token,
        Guid branchId, JsonElement offer, object createBody)
    {
        var offerId = offer.GetProperty("id").GetGuid();
        var path = $"{Offers}/{offerId}";
        return
        [
            await GetAsync(host, token, offerId),
            await host.SendAsync(HttpMethod.Get, $"/v1/provider/branches/{branchId}/offers", token),
            await PatchOfferAsync(host, token, offer, new { sku = "MINE" }),
            // Before If-Match, before the body is looked at (architect lesson "on a resource id, check permission
            // before anything else answers").
            await host.SendAsync(HttpMethod.Patch, path, token, new { priceAmount = "not a number" }),
            await CreateAsync(host, token, createBody),
            await host.SendAsync(HttpMethod.Post, Offers, token, createBody),
            // Slice 2: each transition with and without If-Match, and a confirm with and without its key, with a body
            // that would be refused, all before any 428, 400 or 412.
            await TransitionAsync(host, token, offer, "publish"),
            await TransitionAsync(host, token, offer, "publish", sendsVersion: false),
            await TransitionAsync(host, token, offer, "pause"),
            await TransitionAsync(host, token, offer, "pause", sendsVersion: false),
            await TransitionAsync(host, token, offer, "delete"),
            await TransitionAsync(host, token, offer, "delete", sendsVersion: false),
            await ConfirmAsync(host, token, offerId, new { fields = new[] { "PRICE" } }),
            await host.SendAsync(HttpMethod.Post, $"{path}/confirm", token, new { fields = "PRICE" })
        ];
    }

    private static async Task AssertAllNotFoundAsync(IEnumerable<HttpResponseMessage> answers)
    {
        foreach (var answer in answers)
        {
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
            var problem = await ProviderApiTestHost.JsonAsync(answer);
            Assert.Equal(("not_found", "Not found."), (problem.GetProperty("code").GetString(),
                problem.GetProperty("detail").GetString()));
        }
    }

    [Fact]
    public async Task Another_business_and_a_sibling_branch_s_staff_get_the_same_404_everywhere()
    {
        // S-1: another business's ids, and a sibling branch's ids for a BRANCH_MANAGER or CATALOG_EDITOR of one branch.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var sibling = await SiblingBranchOfOwnerAsync(host, branch);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var stranger = await ManagedBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", branch.BusinessIdText, sibling);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, sibling);

        foreach (var caller in new[] { stranger.Owner.Token, manager.Token, editor.Token })
            await AssertAllNotFoundAsync(await EveryEndpointAsync(host, caller, branch.BranchId, offer,
                await FanAsync(branch.BranchId)));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
        await CreatedOfferAsync(host, editor.Token, await FanAsync(sibling));
        await CreatedOfferAsync(host, manager.Token,
            await FanAsync(sibling, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
    }

    [Fact]
    public async Task A_catalog_editor_edits_offers_of_its_branch_and_nothing_else()
    {
        // S-2: no branch.* or business.*, and a role row's permissions[] grants nothing more until ST-102. Any role
        // reads the business (ST-053 design §17.2), without the owner's permission or the legal name (S-12, S-14).
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        await ExecuteAsync("""
            UPDATE identity.role_assignments SET permissions = '{business.profile.edit,branch.profile.edit}'
            WHERE user_id = @user
            """, new { user = editor.UserId });

        var offer = await CreatedOfferAsync(host, editor.Token, await FanAsync(branch.BranchId));
        var patched = await PatchOfferAsync(host, editor.Token, offer, new { sku = "ED-1" });
        var branchRead = await host.SendAsync(HttpMethod.Get, $"{Branches}/{branch.BranchId}", editor.Token);
        var branchPatch = await host.SendAsync(HttpMethod.Patch, $"{Branches}/{branch.BranchId}", editor.Token,
            new { name = "Renamed" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" });
        var business = await host.SendAsync(HttpMethod.Get, $"/v1/provider/businesses/{branch.BusinessId}",
            editor.Token);
        var businessPatch = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{branch.BusinessId}",
            editor.Token, new { description = "Ours now" },
            new Dictionary<string, string> { ["If-Match"] = $"\"{business.Headers.ETag?.Tag.Trim('"')}\"" });

        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        Assert.Equal(editor.UserId, await ScalarAsync<Guid>("SELECT updated_by FROM catalog.offers WHERE id = @id",
            new { id = offer.GetProperty("id").GetGuid() }));
        foreach (var answer in new[] { branchRead, branchPatch, businessPatch })
            await AssertProblemAsync(answer, HttpStatusCode.NotFound, "not_found");
        var read = await ProviderApiTestHost.JsonAsync(business);
        Assert.Equal(0, read.GetProperty("permissions").GetArrayLength());
        Assert.False(read.TryGetProperty("legalName", out _));
    }

    [Fact]
    public async Task A_role_row_naming_another_business_s_branch_grants_nothing()
    {
        // S-1: roles are read for the branch's own business, so an ops slip can't open another business's branch.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var other = await ManagedBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", other.BusinessIdText, branch.BranchId);

        await AssertProblemAsync(await CreateAsync(host, editor.Token, await FanAsync(branch.BranchId)),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Role_holders_write_offers_only_for_a_verified_managed_business()
    {
        // S-14: an orphaned listing's staff can't create or edit; nothing is written.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        var offer = await CreatedOfferAsync(host, editor.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @id",
            new { id = branch.BusinessId });

        var create = await CreateAsync(host, editor.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var patch = await PatchOfferAsync(host, editor.Token, offer, new { sku = "X-1" });
        var read = await OfferAsync(host, editor.Token, offer.GetProperty("id").GetGuid());
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_status = 'MANAGED', verification_status = 'REVOKED'
            WHERE id = @id
            """, new { id = branch.BusinessId });
        var revoked = await PatchOfferAsync(host, editor.Token, offer, new { sku = "X-1" });

        await AssertProblemAsync(create, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        await AssertProblemAsync(patch, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        await AssertProblemAsync(revoked, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        Assert.Equal("STALE", read.GetProperty("price").GetProperty("freshness").GetString());
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
    }

    [Fact]
    public async Task A_creator_loses_branch_and_offer_access_for_good_once_verification_is_revoked()
    {
        // S-13 (HIGH): VERIFIED, then REVOKED with its OWNER role revoked: the creator rule does not wake up.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'REVOKED', management_status = 'UNMANAGED'
            WHERE id = @id;
            UPDATE identity.role_assignments SET status = 'REVOKED' WHERE business_id = @id AND role = 'OWNER';
            """, new { id = branch.BusinessId });

        await AssertAllNotFoundAsync(await EveryEndpointAsync(host, branch.Creator.Token, branch.BranchId, offer,
            await FanAsync(branch.BranchId)));
        await AssertProblemAsync(
            await host.SendAsync(HttpMethod.Get, $"{Branches}/{branch.BranchId}", branch.Creator.Token),
            HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/provider/businesses/{branch.BusinessId}", branch.Creator.Token),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_creator_keeps_a_draft_with_a_pending_claim_but_not_one_that_was_published()
    {
        // S-13: PENDING keeps the draft open; a business ever published ends the creator rule.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'PENDING' WHERE id = @id",
            new { id = branch.BusinessId });
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("UPDATE provider.businesses SET publication_status = 'HIDDEN' WHERE id = @id",
            new { id = branch.BusinessId });

        await AssertProblemAsync(await GetAsync(host, branch.Creator.Token, offer.GetProperty("id").GetGuid()),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_offer_of_an_archived_branch_is_not_found()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await ExecuteAsync("UPDATE provider.branches SET archived_at = now(), status = 'ARCHIVED' WHERE id = @id",
            new { id = branch.BranchId });

        await AssertAllNotFoundAsync(await EveryEndpointAsync(host, branch.Creator.Token, branch.BranchId, offer,
            await FanAsync(branch.BranchId)));
    }

    [Fact]
    public async Task A_missing_branch_an_archived_business_and_an_offer_filed_under_another_business_are_not_found()
    {
        // S-1: ids are resolved inside their business, from the rows; an offer whose business isn't its branch's (an
        // ops slip) answers as a missing one.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var misfiled = await CreatedOfferAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        await ExecuteAsync("UPDATE catalog.offers SET business_id = @other WHERE id = @id",
            new { other = Guid.CreateVersion7(), id = misfiled.GetProperty("id").GetGuid() });

        await AssertProblemAsync(await CreateAsync(host, branch.Creator.Token, await FanAsync(Guid.CreateVersion7())),
            HttpStatusCode.NotFound, "not_found");
        await AssertAllNotFoundAsync([await GetAsync(host, branch.Creator.Token, misfiled.GetProperty("id").GetGuid()),
            await PatchOfferAsync(host, branch.Creator.Token, misfiled, new { sku = "M-1" })]);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id",
            new { id = branch.BusinessId });
        await AssertAllNotFoundAsync(await EveryEndpointAsync(host, branch.Creator.Token, branch.BranchId, offer,
            await FanAsync(branch.BranchId)));
    }

    [Fact]
    public async Task A_user_makes_at_most_the_configured_writes_a_minute()
    {
        // 03 §4.3, S-5, BUG-030: every write to a person's own paths counts, their account's too; reads don't; each
        // user has their own bucket.
        await using var host = Host(new Dictionary<string, string?>
        {
            ["RateLimits:WritesPerUserPerMinute"] = "4"
        });
        var other = await DraftBranchAsync(host);
        var branch = await DraftBranchAsync(host); // three writes: the consents, the business and the branch

        await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var reads = await host.SendAsync(HttpMethod.Get, $"/v1/provider/branches/{branch.BranchId}/offers",
            branch.Creator.Token);
        var head = await host.SendAsync(HttpMethod.Head, $"{Offers}/{Guid.CreateVersion7()}", branch.Creator.Token);
        var options = await host.SendAsync(HttpMethod.Options, Offers, branch.Creator.Token);
        var guest = await host.Auth.Client.PostAsync("/v1/provider/no-such-path", null);
        var refused = await CreateAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var otherUser = await CreateAsync(host, other.Creator.Token, await FanAsync(other.BranchId));

        Assert.Equal(HttpStatusCode.OK, reads.StatusCode);
        Assert.All(new[] { head, options, guest }, answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.InRange(int.Parse(refused.Headers.GetValues("Retry-After").Single()), 1, 60);
        await CreatedAsync(otherUser);
    }

    /// <summary>A second branch of a managed business, added by its OWNER.</summary>
    private async Task<Guid> SiblingBranchOfOwnerAsync(ProviderApiTestHost host, OfferBranch branch)
    {
        var sibling = await CreatedAsync(await host.PostAsync(Branches, branch.Owner.Token,
            ServiceArea(branch.BusinessIdText, Home())));
        return sibling.GetProperty("id").GetGuid();
    }
}
