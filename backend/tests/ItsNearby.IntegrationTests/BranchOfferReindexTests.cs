using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 3 (design §13.3, §23.4.2; S-5): the coalesced branch offer reindex, one generation row a branch and
/// one job chain at a time, as the worker runs it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchOfferReindexTests(PostgresFixture database) : OfferIndexingTestBase(database)
{
    [Fact]
    public async Task Fifty_branch_edits_in_a_row_make_one_running_chain_and_one_more_pass()
    {
        // §23.4.2 (S-5): the generation row coalesces requests; the chain's end starts one pass for all of them.
        await using var host = Host();
        var (branch, _) = await IndexedFanAsync(host);

        for (var edit = 0; edit < 50; edit++)
            await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
                BranchUpdated(branch, BranchChangedFields.ServiceAreas));
        var queuedByTheEdits = await ReindexJobsAsync(branch.BranchId);
        var jobsRun = await RunReindexJobsAsync();

        Assert.Single(queuedByTheEdits);
        Assert.Equal(2, jobsRun);
        Assert.Equal((50L, (long?)null), await GenerationAsync(branch.BranchId));
    }

    [Fact]
    public async Task A_reindex_pages_through_the_branch_and_deletes_offers_that_are_no_longer_public()
    {
        // §13.3: both lists paged in uuid order, a batch a job, cut as the rebuild cuts them (IndexBatches).
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var offerIds = new List<Guid>();
        foreach (var brand in new[] { "Havells", "Bajaj", "Usha", "Orient", "Crompton" })
        {
            var fan = await FanAsync(branch.BranchId, name: $"{brand} fan", brand: brand, model: "Breeze");
            fan["publish"] = true;
            offerIds.Add(OfferId(await CreatedOfferAsync(host, branch.Owner.Token, fan)));
        }
        foreach (var offerId in offerIds) await DeliverOfferEventAsync(offerId);
        await ExecuteAsync("UPDATE catalog.offers SET status = 'PAUSED' WHERE id = @id", new { id = offerIds[2] });

        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.ServiceAreas));
        var jobsRun = await RunReindexJobsAsync(batchSize: 2);

        Assert.Equal(3, jobsRun);
        Assert.Equal(offerIds.Where((_, index) => index != 2).Order(UuidOrder.Instance),
            await IndexedOfferIdsAsync(branch.BranchId));
        foreach (var offerId in offerIds.Where((_, index) => index != 2))
            Assert.True((await DocumentAsync(offerId)).IsSearchable);
    }

    [Fact]
    public async Task A_request_restarts_a_chain_gone_silent_and_the_old_chains_batch_then_stops()
    {
        // §23.4.2 as built: a chain whose job died would otherwise block the branch's reindex for good.
        await using var host = Host();
        var (branch, _) = await IndexedFanAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Location));
        await ExecuteAsync("""
            UPDATE search.branch_offer_reindex SET running_since = now() - interval '31 minutes'
            WHERE branch_id = @id
            """, new { id = branch.BranchId });

        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Location));
        var queued = await ReindexJobsAsync(branch.BranchId);
        var jobsRun = await RunReindexJobsAsync();

        Assert.Equal([1L, 2L], queued.Select(job => job.Generation).Order());
        Assert.Equal(2, jobsRun);
        Assert.Equal((2L, (long?)null), await GenerationAsync(branch.BranchId));
    }

    [Fact]
    public async Task A_request_with_no_branch_or_offer_writes_nothing_and_a_batch_without_its_row_stops()
    {
        // A business with no branch queues nothing; a branch with no offer document hides nothing; a batch whose
        // generation row is gone (a restore, a clean-up by hand) ends instead of failing on every retry.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var jobsBefore = await ReindexJobCountAsync();

        await DeliverAsync(ProviderEvents.ProviderVerified, Guid.CreateVersion7());
        var jobsForNoBranch = await ReindexJobCountAsync() - jobsBefore;
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Location));
        await ExecuteAsync("DELETE FROM search.branch_offer_reindex WHERE branch_id = @id",
            new { id = branch.BranchId });
        var jobsRun = await RunReindexJobsAsync();

        Assert.Equal((0, 1), (jobsForNoBranch, jobsRun));
        Assert.Empty(await IndexedOfferIdsAsync(branch.BranchId));
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT count(*)::int FROM search.branch_offer_reindex WHERE branch_id = @id
            """, new { id = branch.BranchId }));
    }

    private Task<int> ReindexJobCountAsync() => ScalarAsync<int>(
        "SELECT count(*)::int FROM platform.jobs WHERE type = 'search.reindex-branch-offers'");
}
