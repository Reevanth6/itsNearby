using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-119 slice 7 (design §4.6): what a claimant prepared for a listing decides nothing, so it is kept for a shorter
/// time than the claim's papers and words, and goes at once with the account.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    [Theory]
    [InlineData("WITHDRAWN", 0, false)]
    [InlineData("EXPIRED", 0, false)]
    [InlineData("REVOKED", 0, false)]
    [InlineData("REJECTED", 30, true)] // its last day to appeal may still be running
    [InlineData("REJECTED", 32, false)]
    [InlineData("APPROVED", 89, true)]
    [InlineData("APPROVED", 91, false)]
    public async Task A_listing_draft_goes_when_its_own_time_is_over(string status, int daysAgo, bool isKept)
    {
        var claimId = await SeedClosedClaimAsync(status, TimeSpan.FromDays(daysAgo) + TimeSpan.FromMinutes(1));
        await SeedListingDraftAsync(claimId);

        await RunRetentionAsync();

        Assert.Equal(isKept ? 1 : 0, await ListingDraftsAsync(claimId));
        Assert.True(await WordsLeftAsync(claimId) > 0); // the claim's own words stay their year or three
    }

    [Fact]
    public async Task The_draft_of_an_appealed_claim_stays()
    {
        var claimId = await SeedClosedClaimAsync("REJECTED", TimeSpan.FromDays(40));
        await SeedListingDraftAsync(claimId);
        await ExecuteAsync("UPDATE provider.claims SET status = 'APPEALED' WHERE id = @id", claimId);

        await RunRetentionAsync();

        Assert.Equal(1, await ListingDraftsAsync(claimId));
    }

    [Fact]
    public async Task A_run_deletes_the_drafts_longest_due_first_and_waits_for_nobody()
    {
        var older = await SeedClosedClaimAsync("WITHDRAWN", TimeSpan.FromDays(9));
        var newer = await SeedClosedClaimAsync("WITHDRAWN", TimeSpan.FromDays(5));
        var held = await SeedClosedClaimAsync("WITHDRAWN", TimeSpan.FromDays(20));
        foreach (var claimId in new[] { older, newer, held }) await SeedListingDraftAsync(claimId);
        await using var other = await database.DataSource.OpenConnectionAsync();
        await using var holding = await other.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT 1 FROM provider.claim_listing_drafts WHERE claim_id = @held FOR UPDATE",
            new { held }, holding);

        var job = new ClaimEvidenceRetentionJob(new OutboxWriter(new UuidV7Generator()), new ClaimReviewOptions(),
            TestAudit.Log, _retentionLog.For<ClaimEvidenceRetentionJob>())
        { ListingDraftsPerRun = 1 };
        await RunAsync(job, new { }).WaitAsync(RunLimit);

        Assert.Equal((0, 1, 1), (await ListingDraftsAsync(older), await ListingDraftsAsync(newer),
            await ListingDraftsAsync(held)));
    }

    [Fact]
    public async Task The_listing_drafts_gauge_tells_how_long_ago_the_oldest_should_have_gone()
    {
        var kept = await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(10));
        await SeedListingDraftAsync(kept);
        var none = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestDueListingDraftSeconds];
        await SeedListingDraftAsync(await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(93)));

        var late = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestDueListingDraftSeconds];

        Assert.Equal(0, none);
        Assert.InRange(late, TimeSpan.FromDays(3).TotalSeconds - 60, TimeSpan.FromDays(3).TotalSeconds + 60);
    }

    [Fact]
    public async Task A_deleted_account_loses_every_listing_draft_at_once()
    {
        var claimant = Guid.CreateVersion7();
        var approved = await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(1), claimant);
        var someoneElses = await SeedClosedClaimAsync("APPROVED", TimeSpan.FromDays(1));
        foreach (var claimId in new[] { approved, someoneElses }) await SeedListingDraftAsync(claimId);

        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), DeletionRequested(claimant));

        Assert.Equal((0, 1), (await ListingDraftsAsync(approved), await ListingDraftsAsync(someoneElses)));
    }

    private Task SeedListingDraftAsync(Guid claimId) => ExecuteAsync("""
        INSERT INTO provider.claim_listing_drafts (claim_id, display_name, description)
        VALUES (@id, 'Closed Plumbing & Sons', 'Taps, pipes and geysers.')
        """, claimId);

    private Task<int> ListingDraftsAsync(Guid claimId) =>
        ScalarAsync<int>("SELECT count(*) FROM provider.claim_listing_drafts WHERE claim_id = @id", claimId);
}
