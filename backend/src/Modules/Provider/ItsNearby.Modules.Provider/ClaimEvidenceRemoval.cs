using System.Data.Common;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-40.19b (ST-053 §28.1 A9): the claimant takes back a file they attached by mistake, before anyone reviews it:
/// while the claim is a DRAFT, while it waits on them for an item attached since the request, or while a rejected
/// claim can still be appealed, for an item attached since the rejection (ST-093, DEC-066). A file a staff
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
        // submit of the same claim and they for it.
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        var claim = await connection.QuerySingleOrDefaultAsync<RemovableClaim>(new CommandDefinition($"""
            SELECT claim.status, claim.business_id AS businessId, {ClaimAppeals.IsAppealableSql} AS isAppealable,
                   {EvidenceRules.RoundStartedAtSql} AS roundStartedAt
            FROM provider.claims claim
            WHERE claim.id = @claimId AND claim.claimant_user_id = @caller
            FOR UPDATE OF claim
            """, new { claimId, caller, appealWindowDays = dependencies.Review.AppealWindowDays }, transaction,
            cancellationToken: ct));
        if (claim is null) return Result<bool>.Fail(ProviderErrors.NotFound);
        var target = new RemovalTarget(claimId, evidenceId, claim.RoundStartedAt);
        var evidence = EvidenceRules.IsOpenRound(claim.Status, claim.IsAppealable)
            ? await LockEvidenceAsync(connection, transaction, target, ct)
            : null;
        if (evidence is null) return Result<bool>.Fail(await RefusalAsync(connection, transaction, target, ct));
        if (evidence.IsViewed) return Result<bool>.Fail(ProviderErrors.EvidenceReviewed);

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
    /// <remarks>
    /// BUG-022: only a file of the current round (a draft's any file, else one attached after the round began) is
    /// locked, so a removal that is refused locks no row the retention job may hold. Both times are the database's
    /// (<see cref="EvidenceRules.RoundStartedAtSql"/>).
    /// </remarks>
    private static async Task<RemovableEvidence?> LockEvidenceAsync(DbConnection connection,
        DbTransaction transaction, RemovalTarget target, CancellationToken ct)
    {
        var isLocked = await connection.QuerySingleOrDefaultAsync<bool>(new CommandDefinition("""
            SELECT true FROM provider.claim_evidence
            WHERE id = @evidenceId AND claim_id = @claimId AND purged_at IS NULL
              AND (CAST(@roundStartedAt AS timestamptz) IS NULL OR created_at > @roundStartedAt)
            FOR UPDATE
            """, new { target.EvidenceId, target.ClaimId, target.RoundStartedAt }, transaction,
            cancellationToken: ct));
        if (!isLocked) return null;
        var isViewed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM provider.evidence_views WHERE evidence_id = @evidenceId)",
            new { target.EvidenceId }, transaction, cancellationToken: ct));
        return new RemovableEvidence(isViewed);
    }

    /// <summary>
    /// Why a file wasn't locked, read without a lock: not on the claim (or purged) is not found; on it but outside
    /// the round, or the round closed, is refused. A file staff have opened is refused apart, as a conflict.
    /// </summary>
    private static async Task<Error> RefusalAsync(DbConnection connection, DbTransaction transaction,
        RemovalTarget target, CancellationToken ct)
    {
        var isOnClaim = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.claim_evidence
                           WHERE id = @evidenceId AND claim_id = @claimId AND purged_at IS NULL)
            """, new { target.EvidenceId, target.ClaimId }, transaction, cancellationToken: ct));
        return isOnClaim ? ProviderErrors.InvalidTransition : ProviderErrors.NotFound;
    }

    // RoundStartedAt is NULL for a draft (all its files are one round) and for a status with no round.
    private sealed record RemovableClaim(string Status, Guid BusinessId, bool IsAppealable, DateTime? RoundStartedAt);

    private sealed record RemovalTarget(Guid ClaimId, Guid EvidenceId, DateTime? RoundStartedAt);

    private sealed record RemovableEvidence(bool IsViewed);
}
