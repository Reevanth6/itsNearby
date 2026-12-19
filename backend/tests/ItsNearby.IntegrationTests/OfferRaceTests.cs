using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1: the races the offer locks close (design §14; CS-48). Each test holds a row as the other path
/// would, sees the offer writes wait on it (lesson "a race test proves both sides waited"), then lets them go.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferRaceTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task Creates_at_the_branch_limit_add_only_one_offer()
    {
        // The branch row is locked before the count, so two API replicas can't both pass the limit (CS-46).
        await using var host = Host(new Dictionary<string, string?> { ["Catalog:MaxOffersPerBranch"] = "1" });
        var branch = await DraftBranchAsync(host);
        string[] brands = ["Havells", "Crompton", "Usha"];
        var bodies = new List<object>();
        foreach (var brand in brands)
            bodies.Add(await FanAsync(branch.BranchId, name: $"{brand} fan", brand: brand, model: "Mark Two"));
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE",
            new { id = branch.BranchId }, holding);

        var creates = bodies.Select(body => CreateAsync(host, branch.Creator.Token, body)).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 3));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(creates);

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.Equal(2, answers.Count(answer => answer.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE branch_id = @id",
            new { id = branch.BranchId }));
    }

    [Fact]
    public async Task Two_branches_creating_the_same_new_item_at_once_share_one_item()
    {
        // Design §9.1: INSERT … ON CONFLICT DO NOTHING, then read; the second waits on the unique index.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var here = await FanAsync(branch.BranchId);
        var there = await FanAsync(sibling);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR NO KEY UPDATE",
            new { id = branch.BusinessId }, holding);

        var creates = new[] { here, there }.Select(body => CreateAsync(host, branch.Creator.Token, body)).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(creates);

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.StatusCode));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.catalog_items WHERE owner_business_id = @id",
            new { id = branch.BusinessId }));
    }

    [Fact]
    public async Task A_branch_archived_while_a_create_waits_ends_that_create()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        await using var archiver = await Database.DataSource.OpenConnectionAsync();
        await using var archiving = await archiver.BeginTransactionAsync();
        await archiver.ExecuteAsync("""
            UPDATE provider.branches SET archived_at = now(), status = 'ARCHIVED' WHERE id = @id
            """, new { id = branch.BranchId }, archiving);

        var create = CreateAsync(host, branch.Creator.Token, body);
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, archiver.ProcessID));
        await archiving.CommitAsync();

        await AssertProblemAsync(await create, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_claim_approved_while_a_creators_patch_waits_ends_that_patch()
    {
        // S-13 under the lock: the creator's access is decided on the business row locked FOR SHARE, so a decision's
        // UPDATE and the patch take turns, and the patch that waited sees the new OWNER.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var claimant = await host.SignInAsUserAsync();
        await using var decision = await Database.DataSource.OpenConnectionAsync();
        await using var deciding = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            new { id = branch.BusinessId }, deciding);
        await decision.ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_reason)
            VALUES (@id, @user, 'OWNER', @business, 'integration test')
            """, new { id = Guid.CreateVersion7(), user = claimant.UserId, business = branch.BusinessId }, deciding);

        var patch = PatchOfferAsync(host, branch.Creator.Token, offer, new { sku = "LATE-1" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, decision.ProcessID));
        await deciding.CommitAsync();

        await AssertProblemAsync(await patch, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_offer_removed_while_a_patch_waits_ends_that_patch()
    {
        // The patch checks the offer again on its locked row: removed meanwhile, it is gone (404), not edited.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await using var remover = await Database.DataSource.OpenConnectionAsync();
        await using var removing = await remover.BeginTransactionAsync();
        await remover.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE",
            new { id = branch.BranchId }, removing);
        await remover.ExecuteAsync("UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() WHERE id = @id",
            new { id = offer.GetProperty("id").GetGuid() }, removing);

        var patch = PatchOfferAsync(host, branch.Creator.Token, offer, new { sku = "GONE-1" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, remover.ProcessID));
        await removing.CommitAsync();

        await AssertProblemAsync(await patch, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_patch_waits_for_a_branch_publish_and_then_goes_on()
    {
        // A publish holds the business FOR NO KEY UPDATE (§14): the offer write's FOR SHARE waits, then runs.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        await using var publisher = await Database.DataSource.OpenConnectionAsync();
        await using var publishing = await publisher.BeginTransactionAsync();
        await publisher.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR NO KEY UPDATE",
            new { id = branch.BusinessId }, publishing);

        var patch = PatchOfferAsync(host, branch.Owner.Token, offer, new { sku = "WAITED-1" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, publisher.ProcessID));
        await publishing.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await patch).StatusCode);
    }

    [Fact]
    public async Task Patches_at_one_version_change_the_offer_once_and_the_next_write_still_runs()
    {
        // The offer row is locked before its version is compared; the patch that returns 412 releases its locks.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @id FOR NO KEY UPDATE",
            new { id = branch.BranchId }, holding);

        var patches = Enumerable.Range(1, 3).Select(attempt =>
            PatchOfferAsync(host, branch.Creator.Token, offer, new { priceAmount = 2000 + attempt })).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 3));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(patches);
        var next = await PatchOfferAsync(host, branch.Creator.Token,
            await OfferAsync(host, branch.Creator.Token, offer.GetProperty("id").GetGuid()), new { sku = "NEXT-1" });

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, answers.Count(answer => answer.StatusCode == HttpStatusCode.PreconditionFailed));
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.Equal(offer.GetProperty("version").GetInt32() + 2, await ScalarAsync<int>(
            "SELECT version FROM catalog.offers WHERE id = @id", new { id = offer.GetProperty("id").GetGuid() }));
    }

    [Fact]
    public async Task A_publish_waits_for_a_verification_revocation_and_is_then_refused()
    {
        // §14, S-14: the publish reads the business FOR SHARE, so a decision's UPDATE and the publish take turns, and
        // the publish that waited sees the business no longer VERIFIED.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        await using var revoker = await Database.DataSource.OpenConnectionAsync();
        await using var revoking = await revoker.BeginTransactionAsync();
        await revoker.ExecuteAsync("UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id",
            new { id = branch.BusinessId }, revoking);

        var publish = TransitionAsync(host, branch.Owner.Token, draft, "publish");
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, revoker.ProcessID));
        await revoking.CommitAsync();

        await AssertProblemAsync(await publish, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        Assert.Equal("DRAFT", await ScalarAsync<string>("SELECT status FROM catalog.offers WHERE id = @id",
            new { id = draft.GetProperty("id").GetGuid() }));
        Assert.Empty(await OfferEventsAsync(draft.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task A_confirm_waits_for_an_edit_of_the_same_offer_and_confirms_what_it_left()
    {
        // §14: the confirm takes the offer FOR NO KEY UPDATE after the branch, so it runs after the edit that holds it.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        await using var editor = await Database.DataSource.OpenConnectionAsync();
        await using var editing = await editor.BeginTransactionAsync();
        await editor.ExecuteAsync("""
            UPDATE catalog.offers SET stock_status = 'OUT_OF_STOCK' WHERE id = @offerId
            """, new { offerId }, editing);

        var confirm = ConfirmAsync(host, branch.Owner.Token, offerId, new { fields = new[] { "STOCK" } });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, editor.ProcessID));
        await editing.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await confirm).StatusCode);
        Assert.Equal("OUT_OF_STOCK", await ScalarAsync<string>("""
            SELECT stock_status FROM catalog.offer_stock_confirmations WHERE offer_id = @offerId
            ORDER BY confirmed_at DESC, id DESC LIMIT 1
            """, new { offerId }));
    }

    [Fact]
    public async Task An_offer_removed_while_a_publish_and_a_confirm_wait_answers_both_404()
    {
        // The unlocked check passed; the offer is read again under the branch lock, so a removal that committed
        // meanwhile is the same 404 as a missing offer (S-1), and nothing is written.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        await using var remover = await Database.DataSource.OpenConnectionAsync();
        await using var removing = await remover.BeginTransactionAsync();
        await remover.ExecuteAsync("""
            SELECT 1 FROM provider.branches WHERE id = @branchId FOR NO KEY UPDATE;
            UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() WHERE id = @offerId;
            """, new { branchId = branch.BranchId, offerId }, removing);

        var publish = TransitionAsync(host, branch.Owner.Token, offer, "publish");
        var confirm = ConfirmAsync(host, branch.Owner.Token, offerId, new { fields = new[] { "PRICE" } });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, remover.ProcessID, 2));
        await removing.CommitAsync();

        await AssertProblemAsync(await publish, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await confirm, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_price_history WHERE offer_id = @offerId", new { offerId }));
    }
}
