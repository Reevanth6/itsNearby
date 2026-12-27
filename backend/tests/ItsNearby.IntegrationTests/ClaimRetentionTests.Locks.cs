using System.Net;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-022 (ST-093 design §4.3, CS-45, CS-48): the retention job never waits on a lock while it holds rows. Each test
/// holds what another path holds (a decision's evidence row, a removal's claimant lock) and shows the job ends, leaves
/// what it couldn't take for the next run, and takes it then.
/// </summary>
public sealed partial class ClaimRetentionTests
{
    [Fact]
    public async Task A_purge_holding_the_claimant_makes_an_attach_of_its_file_wait_and_refuses_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var second = await host.ClaimAsync(claim.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        var secondClaim = (await ProviderApiTestHost.JsonAsync(second)).GetProperty("id").GetString()!;
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RetentionJob().HandleAsync(new JobExecution(Guid.CreateVersion7(), RetentionJob().JobType, "{}", 1,
            null, connection, transaction), CancellationToken.None);

        // The purge holds the claimant lock until it commits, so the attach waits and then finds the file purged.
        var attach = AttachRawAsync(host, claim.AccessToken, secondClaim, claim.MediaId);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, connection.ProcessID, waiting: 1));
        await transaction.CommitAsync();

        Assert.Equal("evidence_not_ready", await AuthTestHost.ErrorCodeOf(await attach));
        Assert.Contains(claim.MediaId, await PurgedFilesAsync(claim.ClaimantId));
    }

    [Fact]
    public async Task The_stamp_leaves_a_row_another_transaction_holds_for_the_next_run()
    {
        // A decision updating the claim's evidence holds its rows in its own order: the stamp must not wait on one.
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(10));
        await DateFilesBackAsync(claim, TimeSpan.FromDays(11));
        await using var decision = await database.DataSource.OpenConnectionAsync();
        await using var held = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync("UPDATE provider.claim_evidence SET status = status WHERE id = @id",
            new { id = claim.EvidenceId }, held);

        await RunRetentionAsync();
        await RunRetentionAsync(); // held through two runs (security ST-093 S-1): counted, and the gauge sees it
        var whileHeld = (await RetentionUntilAsync(claim.EvidenceId), await PhotoRetentionUntilAsync(claim));
        var photoVersion = await PhotoRowVersionAsync(claim);
        var undatedWhileHeld = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestUndatedSeconds];
        await held.RollbackAsync();
        await RunRetentionAsync();

        Assert.Equal(2, _retentionLog.Entries.Count(entry =>
            entry.Message == "Claim evidence retention left 1 held rows to date on the next run"));
        Assert.InRange(undatedWhileHeld, TimeSpan.FromDays(10).TotalSeconds - 60,
            TimeSpan.FromDays(10).TotalSeconds + 60);
        Assert.Equal(0, (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestUndatedSeconds]);
        Assert.Null(whileHeld.Item1);
        Assert.NotNull(whileHeld.Item2);
        Assert.Equal(whileHeld.Item2, await RetentionUntilAsync(claim.EvidenceId));
        // A row already dated right is neither written nor locked again (its row version is unchanged).
        Assert.Equal(photoVersion, await PhotoRowVersionAsync(claim));
    }

    [Fact]
    public async Task A_removal_waiting_on_a_held_row_and_the_job_both_finish()
    {
        // The cycle BUG-022 names: a removal holds the claimant lock and waits on a file's row; the job must neither
        // wait on that row (the stamp skips it) nor on the claimant (the purge only tries the lock).
        await using var host = new ProviderApiTestHost(database);
        var due = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var appealable = await ClaimOfAsync(host, due.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        await ReadyAndSubmitAsync(host, due.AccessToken, appealable);
        await MoveAsync(appealable, "REJECTED", TimeSpan.FromDays(1));
        var added = await AttachRawAsync(host, due.AccessToken, appealable,
            Guid.Parse(await EvidenceFiles.UploadAsync(host, database, due.AccessToken, "application/pdf")));
        var addedId = Guid.Parse((await ProviderApiTestHost.JsonAsync(added)).GetProperty("id").GetString()!);
        await using var decision = await database.DataSource.OpenConnectionAsync();
        await using var held = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync("UPDATE provider.claim_evidence SET status = status WHERE id = @id",
            new { id = addedId }, held);
        var removal = host.SendAsync(HttpMethod.Delete, $"/v1/provider/claims/{appealable}/evidence/{addedId}",
            due.AccessToken);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, decision.ProcessID, waiting: 1));

        await RunRetentionAsync();
        var purgedWhileBusy = await PurgedAtAsync(due.EvidenceId);
        await held.RollbackAsync();
        var removed = await removal;
        await RunRetentionAsync();

        Assert.Null(purgedWhileBusy);
        Assert.Contains(_retentionLog.Entries, entry =>
            entry.Message == "Claim evidence retention left 1 busy claimants for the next run");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.NotNull(await PurgedAtAsync(due.EvidenceId));
    }

    [Fact]
    public async Task A_refused_removal_waits_on_no_row()
    {
        // BUG-022: a file outside the round is refused before any row lock, so a removal of a dated row never joins
        // the job's (or a decision's) row locks. Here another transaction holds the row: a removal that locked first
        // would wait on it and miss the limit.
        await using var host = new ProviderApiTestHost(database);
        // Rejected now: its files are from before the rejection (the helper doesn't date them back).
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.Zero);
        await using var decision = await database.DataSource.OpenConnectionAsync();
        await using var held = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync("UPDATE provider.claim_evidence SET status = status WHERE id = @id",
            new { id = claim.EvidenceId }, held);

        var removal = await host.SendAsync(HttpMethod.Delete,
            $"/v1/provider/claims/{claim.ClaimId}/evidence/{claim.EvidenceId}", claim.AccessToken).WaitAsync(RunLimit);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, removal.StatusCode); // from before the rejection
    }

    [Fact]
    public async Task The_gauge_tells_how_long_the_oldest_due_file_has_waited()
    {
        await using var host = new ProviderApiTestHost(database);
        var none = await ReadGaugeAsync();
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(368)); // due 3 days ago
        await using (var busy = await database.DataSource.OpenConnectionAsync())
        await using (var held = await busy.BeginTransactionAsync())
        {
            await ProviderLocks.LockClaimantAsync(busy, held, claim.ClaimantId, CancellationToken.None);
            await RunRetentionAsync(); // dates the rows, leaves the busy claimant's purge
            await held.RollbackAsync();
        }

        var waited = await ReadGaugeAsync();

        Assert.Equal([0, 0], [none[ClaimEvidenceRetentionGauge.OldestDueSeconds],
            none[ClaimEvidenceRetentionGauge.OldestUndatedSeconds]]);
        Assert.InRange(waited[ClaimEvidenceRetentionGauge.OldestDueSeconds], TimeSpan.FromDays(3).TotalSeconds - 60,
            TimeSpan.FromDays(3).TotalSeconds + 60);
        Assert.Equal(0, waited[ClaimEvidenceRetentionGauge.OldestUndatedSeconds]); // dated, only not purged
    }

    [Fact]
    public async Task A_file_added_for_an_appeal_days_after_the_rejection_is_not_late()
    {
        // DEC-066: a rejected claim takes files until its appeal, dated by the next daily run. Counted from the
        // rejection, one added on day 10 would read as 10 days late and raise the alert for normal use.
        await using var host = new ProviderApiTestHost(database);
        await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(10)); // the helper's files are added now

        var undated = (await ReadGaugeAsync())[ClaimEvidenceRetentionGauge.OldestUndatedSeconds];

        Assert.InRange(undated, 0, 60);
    }

    /// <summary>The claim's files, added some time ago.</summary>
    private async Task DateFilesBackAsync(ClosedClaim claim, TimeSpan ago)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE provider.claim_evidence SET created_at = now() - @ago WHERE claim_id = @claimId",
            new { claimId = Guid.Parse(claim.ClaimId), ago });
    }

    /// <summary>Each reading of the gauge source by name; the source names itself and each of its gauges.</summary>
    private async Task<Dictionary<string, double>> ReadGaugeAsync()
    {
        var gauge = new ClaimEvidenceRetentionGauge(new ClaimReviewOptions());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var readings = await gauge.ReadAsync(connection, transaction, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal("claim-evidence-retention", gauge.Name);
        Assert.Equal(gauge.Gauges.Select(definition => definition.Name), readings.Select(reading => reading.Name));
        return readings.ToDictionary(reading => reading.Name, reading => reading.Value);
    }

    private async Task<string> PhotoRowVersionAsync(ClosedClaim claim)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT xmin::text FROM provider.claim_evidence WHERE claim_id = @claimId AND id <> @evidenceId",
            new { claimId = Guid.Parse(claim.ClaimId), evidenceId = claim.EvidenceId }) ?? "";
    }

    /// <summary>The storefront photo's evidence row, the claim's other file.</summary>
    private async Task<DateTime?> PhotoRetentionUntilAsync(ClosedClaim claim)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<DateTime?>(
            "SELECT retention_until FROM provider.claim_evidence WHERE claim_id = @claimId AND id <> @evidenceId",
            new { claimId = Guid.Parse(claim.ClaimId), evidenceId = claim.EvidenceId });
    }
}
