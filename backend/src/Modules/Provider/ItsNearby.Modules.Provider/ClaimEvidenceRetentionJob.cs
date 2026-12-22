using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// OD-11, PROV-02.3: claim evidence is kept for a time after its claim closes, then purged, daily (ARC-04.8).
/// First each closed claim's evidence is given its <c>retention_until</c>, dated by the history row of the claim's
/// last move (a rejection 1 year, an approval or a revocation 3 years, a withdrawal or an expiry 1 year), and a
/// claim reopened by an appeal has it cleared. Then up to BatchSize due rows are purged, one claimant at a time
/// under the claimant lock that attach takes: the encrypted reference is removed and <c>purged_at</c> set, and the
/// files no unpurged row holds go to Media in one ClaimEvidencePurged per claimant (Media deletes the objects).
/// </summary>
public sealed class ClaimEvidenceRetentionJob(OutboxWriter outbox, ClaimReviewOptions review, IAuditLog audit,
    ILogger<ClaimEvidenceRetentionJob> logger) : IJobHandler
{
    public const string JobTypeName = "provider.claim-evidence-retention";
    public const int BatchSize = 100;
    private const string ClaimAggregate = "Claim";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    /// <summary>Claims whose evidence has a retention time (SM-02 end states).</summary>
    internal static readonly string[] ClosedStatuses =
    [
        ClaimStatuses.Approved, ClaimStatuses.Rejected, ClaimStatuses.Withdrawn, ClaimStatuses.Revoked,
        ClaimStatuses.Expired
    ];

    public string JobType => JobTypeName;

    /// <summary>True when an evidence row of this file was purged: Media may be deleting it.</summary>
    public static async Task<bool> IsPurgedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid mediaAssetId, CancellationToken ct) =>
        await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.claim_evidence
                           WHERE media_asset_id = @mediaAssetId AND purged_at IS NOT NULL)
            """, new { mediaAssetId }, transaction, cancellationToken: ct));

    /// <remarks>
    /// BUG-020 (CS-45): the job never waits on a lock while it holds rows. The stamp's row locks last to the commit,
    /// and the claimant's paths and the moderator's decision take claimant locks, claim rows and evidence rows in
    /// their own orders, so the stamp skips a row another transaction holds (dated on the next run) and the purge
    /// only tries each claimant's lock (a busy claimant waits for the next run). The one wait left is the purge's
    /// own update, on rows of a claimant whose lock it holds, of closed claims; no path holding such a row waits on
    /// the job. The paths that write a closed claim's evidence rows, and their orders: the claimant's removal (the
    /// claimant lock, the claim, then the row; it can't hold that lock while the purge does); a moderator's decision
    /// (<c>DecisionWrites</c>: the business lock, claims, cases, then rows, and no claimant lock after, so it ends
    /// and the purge goes on); the account deletion and Media's holds check (the claimant lock, no evidence row
    /// written). Linking writes rows only of pending claims (STANDARD or HIGH_RISK queues), which have no date.
    /// Skipped claimants and held rows are counted in the log, and two gauges
    /// (<see cref="ClaimEvidenceRetentionGauge"/>) show a backlog or one skipped day after day.
    /// </remarks>
    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var heldRows = await StampAsync(job, ct);
        if (heldRows > 0)
            logger.LogInformation("Claim evidence retention left {HeldRows} held rows to date on the next run",
                heldRows);
        var claimants = (await job.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT claim.claimant_user_id
            FROM (SELECT claim_id FROM provider.claim_evidence
                  WHERE purged_at IS NULL AND retention_until < now()
                  ORDER BY retention_until LIMIT @batchSize) due
            JOIN provider.claims claim ON claim.id = due.claim_id
            ORDER BY claim.claimant_user_id
            """, new { batchSize = BatchSize }, job.Transaction, cancellationToken: ct))).ToList();
        var skipped = 0;
        foreach (var claimant in claimants)
            if (!await PurgeAsync(job, claimant, ct)) skipped++;
        if (skipped > 0)
            logger.LogInformation("Claim evidence retention left {SkippedClaimants} busy claimants for the next run",
                skipped);
    }

    /// <summary>
    /// Dates every closed claim's unpurged evidence, and undates a claim an appeal reopened. A row whose date is
    /// already right isn't written, nor locked: the CTE, run once (<c>MATERIALIZED</c>), picks only rows whose date
    /// changes and locks them <c>FOR NO KEY UPDATE SKIP LOCKED</c> (a view's foreign key can still take its key
    /// share; a row another transaction holds is left for the next run, BUG-020), and the update joins on the id
    /// alone, so it writes only rows the CTE holds and never waits. A row left undated a day is safe: the purge
    /// checks the claim's status again under the claimant lock. A closed claim with no history row for its status
    /// (none should exist) falls back to its decision or last change, so it is never kept for good. Evidence is a
    /// few rows per claim, so this reads every unpurged row once a day (bound it, or date at the move, before
    /// growth volume; ADR-02).
    /// </summary>
    /// <returns>How many rows needed a new date but were held by another transaction (security ST-093 S-1).</returns>
    private Task<long> StampAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            WITH due AS (
              SELECT evidence.id, evidence.retention_until AS current_until,
                     CASE WHEN claim.status = ANY(@closedStatuses) THEN
                       coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                                 WHERE history.claim_id = claim.id AND history.to_status = claim.status),
                                claim.decided_at, claim.updated_at)
                       + make_interval(days => CASE claim.status
                           WHEN 'REJECTED' THEN @rejectedDays
                           WHEN 'APPROVED' THEN @approvedDays
                           WHEN 'REVOKED' THEN @approvedDays
                           ELSE @closedDays END)
                     END AS retention_until
              FROM provider.claim_evidence evidence
              JOIN provider.claims claim ON claim.id = evidence.claim_id
              WHERE evidence.purged_at IS NULL),
            dated AS MATERIALIZED (
              SELECT evidence.id, due.retention_until
              FROM provider.claim_evidence evidence
              JOIN due ON due.id = evidence.id
              WHERE due.current_until IS DISTINCT FROM due.retention_until
              FOR NO KEY UPDATE OF evidence SKIP LOCKED),
            updated AS (
              UPDATE provider.claim_evidence evidence SET retention_until = dated.retention_until
              FROM dated
              WHERE evidence.id = dated.id
              RETURNING evidence.id)
            SELECT (SELECT count(*) FROM due WHERE due.current_until IS DISTINCT FROM due.retention_until)
                   - (SELECT count(*) FROM updated)
            """, new
        {
            closedStatuses = ClosedStatuses, rejectedDays = review.RejectedRetentionDays,
            approvedDays = review.ApprovedRetentionDays, closedDays = review.ClosedRetentionDays
        }, job.Transaction, cancellationToken: ct));

    /// <summary>
    /// One claimant's due evidence, false when their lock is busy (left for the next run, BUG-020). The claimant lock
    /// first (the order of attach), then the rows, checked again under it: a claim reopened since the stamp keeps
    /// its evidence.
    /// </summary>
    private async Task<bool> PurgeAsync(JobExecution job, Guid claimant, CancellationToken ct)
    {
        if (!await ProviderLocks.TryLockClaimantAsync(job.Connection, job.Transaction, claimant, ct)) return false;
        var purged = (await job.Connection.QueryAsync<PurgedEvidence>(new CommandDefinition("""
            WITH purged AS (
              UPDATE provider.claim_evidence evidence
              SET purged_at = now(), reference_ciphertext = NULL, key_version = NULL
              FROM provider.claims claim
              WHERE claim.id = evidence.claim_id AND claim.claimant_user_id = @claimant
                AND claim.status = ANY(@closedStatuses)
                AND evidence.purged_at IS NULL AND evidence.retention_until < now()
              RETURNING evidence.id, evidence.claim_id, claim.business_id, evidence.media_asset_id)
            SELECT purged.id, purged.claim_id AS claimId, purged.business_id AS businessId,
                   purged.media_asset_id AS mediaAssetId,
                   purged.media_asset_id IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM provider.claim_evidence kept
                                   WHERE kept.media_asset_id = purged.media_asset_id AND kept.purged_at IS NULL
                                     AND kept.id <> ALL(SELECT id FROM purged)) AS isReleased
            FROM purged
            ORDER BY purged.id
            """, new { claimant, closedStatuses = ClosedStatuses }, job.Transaction, cancellationToken: ct)))
            .ToList();
        foreach (var evidence in purged) await AuditPurgedAsync(job, evidence, ct);
        // A fixed order, so a retried run publishes the same payload (the uuid text order, as Postgres sorts it).
        var released = purged.Where(evidence => evidence.IsReleased).Select(evidence => evidence.MediaAssetId!.Value)
            .Distinct().OrderBy(id => id.ToString(), StringComparer.Ordinal).ToList();
        if (released.Count == 0) return true;
        await outbox.WriteAsync(job.Connection, job.Transaction, ProviderEvents.ClaimEvidencePurged, ClaimAggregate,
            // A scheduled run has no correlation id: the job itself is the cause.
            claimant, new ClaimEvidencePurgedPayload(claimant, released), job.Id);
        return true;
    }

    /// <summary>ARC-05.1 / OD-11: what the retention removed, by no person, in the purge's transaction.</summary>
    private Task AuditPurgedAsync(JobExecution job, PurgedEvidence evidence, CancellationToken ct) =>
        audit.WriteAsync(job.Connection, job.Transaction, new AuditEntry(AuditActions.EvidencePurged,
            AuditCategories.Privacy, AuditTargets.Evidence, evidence.Id, AuditActor.System,
            job.CorrelationId.GetValueOrDefault(job.Id))
        {
            BusinessId = evidence.BusinessId, Diff = new { evidence.ClaimId, evidence.MediaAssetId }
        }, ct);

    private sealed record PurgedEvidence(Guid Id, Guid ClaimId, Guid BusinessId, Guid? MediaAssetId,
        bool IsReleased);
}
