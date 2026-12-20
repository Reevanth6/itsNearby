using System.Data.Common;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-40.19b (ST-053 §28.1 A9): the claimant takes back a file they attached by mistake, before anyone reviews it:
/// while the claim is a DRAFT, or while it waits on them for an item attached since the request. A file a staff
/// member has opened stays: its view is audited (<c>evidence_views</c>), and the decision may rest on it. The row
/// goes, so the file is no longer held and Media's 30-day sweep deletes it (security ST-050 S-11, DPDP minimisation).
/// </summary>
public sealed class ClaimEvidenceRemoval(IDbConnectionFactory database, ClaimEvidenceDependencies dependencies)
{
    public async Task<Result<bool>> RemoveAsync(Guid caller, Guid claimId, Guid evidenceId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Claimant, then claim row: the order of every claim path (design §5), so this waits for an attach or a
        // submit of the same claim and they for it. The retention job stamps decided claims only, never these.
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        var claim = await connection.QuerySingleOrDefaultAsync<RemovableClaim>(new CommandDefinition("""
            SELECT claim.status, claim.business_id AS businessId,
                   coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                             WHERE history.claim_id = claim.id AND history.to_status = 'INFO_REQUESTED'),
                            claim.created_at) AS requestedAt
            FROM provider.claims claim
            WHERE claim.id = @claimId AND claim.claimant_user_id = @caller
            FOR UPDATE OF claim
            """, new { claimId, caller }, transaction, cancellationToken: ct));
        if (claim is null) return Result<bool>.Fail(ProviderErrors.NotFound);
        var evidence = await LockEvidenceAsync(connection, transaction, claimId, evidenceId, ct);
        if (evidence is null) return Result<bool>.Fail(ProviderErrors.NotFound);
        if (RemovalProblem(claim, evidence) is { } problem) return Result<bool>.Fail(problem);

        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.claim_evidence WHERE id = @evidenceId", new { evidenceId }, transaction,
            cancellationToken: ct));
        await dependencies.Audit.WriteAsync(connection, transaction, caller,
            new ClaimAuditSubject(AuditActions.EvidenceRemoved, AuditTargets.Evidence, evidenceId, claim.BusinessId)
            {
                Diff = new { claimId }
            }, ct);
        await transaction.CommitAsync(ct);
        return Result<bool>.Ok(true);
    }

    /// <summary>
    /// Security ST-053 S-39: the row is locked first and its views read by a second statement. A staff view holds the
    /// row <c>FOR SHARE</c> (<c>EvidenceViewer</c>) until it commits, so this waits for it, and the second statement's
    /// snapshot, taken after the wait, sees the view: one query would have read <c>evidence_views</c> from before it.
    /// No deadlock: after its share lock a view takes only its staff member's advisory lock, and inserts its view and
    /// audit rows; it never waits on the claimant lock or the claim row this holds (CS-45).
    /// </summary>
    private static async Task<RemovableEvidence?> LockEvidenceAsync(DbConnection connection,
        DbTransaction transaction, Guid claimId, Guid evidenceId, CancellationToken ct)
    {
        var createdAt = await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition("""
            SELECT created_at FROM provider.claim_evidence
            WHERE id = @evidenceId AND claim_id = @claimId AND purged_at IS NULL
            FOR UPDATE
            """, new { evidenceId, claimId }, transaction, cancellationToken: ct));
        if (createdAt is not { } attachedAt) return null;
        var isViewed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM provider.evidence_views WHERE evidence_id = @evidenceId)",
            new { evidenceId }, transaction, cancellationToken: ct));
        return new RemovableEvidence(attachedAt, isViewed);
    }

    /// <summary>
    /// A DRAFT's files are the claimant's to change; once asked for more, only what they added since. A file staff
    /// have opened is refused as a conflict: it is part of the review now. Both times are the database's: the request
    /// is written with its <c>now()</c>, and a file's attach time with <c>clock_timestamp()</c> after the claim lock
    /// (<c>ClaimEvidenceService</c>), so an attach made just after a request is never placed before it.
    /// </summary>
    private static Error? RemovalProblem(RemovableClaim claim, RemovableEvidence evidence)
    {
        var isAddedSinceRequest = claim.Status == ClaimStatuses.InfoRequested
                                  && evidence.CreatedAt > claim.RequestedAt;
        if (claim.Status != ClaimStatuses.Draft && !isAddedSinceRequest) return ProviderErrors.InvalidTransition;
        return evidence.IsViewed ? ProviderErrors.EvidenceReviewed : null;
    }

    // RequestedAt is the latest information request; a claim never asked (only an INFO_REQUESTED one reads it) gets
    // its own creation time, so the value is never null.
    private sealed record RemovableClaim(string Status, Guid BusinessId, DateTime RequestedAt);

    private sealed record RemovableEvidence(DateTime CreatedAt, bool IsViewed);
}
