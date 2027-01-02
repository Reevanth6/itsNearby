using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-108 (DEC-128): the record that staff opened a claim's file is kept as long as the file, as two rules read it: an
/// owner can't take back an opened file, and staff delete only a file they opened.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    [Theory]
    [InlineData(true, false, 400, true)] // opened, and the file is still kept
    [InlineData(true, true, 2, false)] // opened, but the file is gone
    [InlineData(true, true, 0, true)] // it still counts toward the hour's limit
    [InlineData(false, false, 2, false)] // asked for, but never opened
    [InlineData(false, false, 0, true)]
    public async Task A_staff_view_goes_once_no_rule_reads_it(bool isOpened, bool isPurged, int daysAgo, bool isKept)
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "APPROVED", TimeSpan.FromDays(10));
        if (isPurged)
            await ExecuteAsync("UPDATE provider.claim_evidence SET purged_at = now() WHERE id = @id", claim.EvidenceId);
        var viewId = await SeedViewAsync(claim.EvidenceId, isOpened, TimeSpan.FromDays(daysAgo));

        await RunRetentionAsync();

        Assert.Equal(isKept, await IsViewKeptAsync(viewId));
    }

    [Fact]
    public async Task A_run_deletes_the_oldest_views_first_and_waits_for_nobody()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "APPROVED", TimeSpan.FromDays(10));
        var older = await SeedViewAsync(claim.EvidenceId, isOpened: false, TimeSpan.FromDays(9));
        var newer = await SeedViewAsync(claim.EvidenceId, isOpened: false, TimeSpan.FromDays(5));
        var held = await SeedViewAsync(claim.EvidenceId, isOpened: false, TimeSpan.FromDays(20));
        await using var other = await database.DataSource.OpenConnectionAsync();
        await using var holding = await other.BeginTransactionAsync();
        await other.ExecuteAsync("SELECT 1 FROM provider.evidence_views WHERE id = @held FOR UPDATE", new { held },
            holding);

        var job = new ClaimEvidenceRetentionJob(new OutboxWriter(new UuidV7Generator()), new ClaimReviewOptions(),
            TestAudit.Log, _retentionLog.For<ClaimEvidenceRetentionJob>())
        { ViewsPerRun = 1 };
        await RunAsync(job, new { }).WaitAsync(RunLimit);

        Assert.Equal((false, true, true), (await IsViewKeptAsync(older), await IsViewKeptAsync(newer),
            await IsViewKeptAsync(held)));
    }

    private async Task<Guid> SeedViewAsync(Guid evidenceId, bool isOpened, TimeSpan ago)
    {
        var viewId = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.evidence_views
              (id, evidence_id, staff_user_id, session_id, created_at, expires_at, used_at)
            VALUES (@viewId, @evidenceId, gen_random_uuid(), gen_random_uuid(), now() - @ago,
                    now() - @ago + interval '1 minute', CASE WHEN @isOpened THEN now() - @ago END)
            """, new { viewId, evidenceId, isOpened, ago });
        return viewId;
    }

    private Task<bool> IsViewKeptAsync(Guid viewId) =>
        ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM provider.evidence_views WHERE id = @id)", viewId);
}
