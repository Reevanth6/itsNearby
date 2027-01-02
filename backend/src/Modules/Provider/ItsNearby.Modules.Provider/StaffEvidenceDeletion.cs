using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-90.2b's body: why the file goes. <see cref="EvidencePurgeReasons"/> has the one reason there is.</summary>
public sealed record DeleteEvidenceRequest(string? ReasonCode);

/// <summary>Why staff deleted a file (DEC-128); migration 0093's check holds the same value.</summary>
public static class EvidencePurgeReasons
{
    public const string ShowsAadhaar = "SHOWS_AADHAAR";
}

/// <summary>The deletion's own errors.</summary>
public static class EvidenceDeletionErrors
{
    /// <summary>A deletion can't be undone and says what the file shows, so its author must have looked at it.</summary>
    public static readonly Error NotOpened = new("evidence_not_opened",
        "Open the file first, then delete it if it shows an Aadhaar number.", StatusCodes.Status409Conflict);

    /// <summary>DEC-128: no approval rests on a file that was deleted.</summary>
    public static readonly Error EvidenceDeleted = new("evidence_deleted",
        "A file this claim needs was deleted. Ask the claimant for another paper before you approve it.",
        StatusCodes.Status409Conflict);
}

/// <summary>
/// API-90.2b (BUG-106, DEC-128): a staff member deletes one file of a claim because it shows an Aadhaar number, which
/// we may not keep. Any reviewer may, on a claim in any status, but not on a case they are part of (OPS-01) nor for a
/// file they haven't opened, so the hourly limit of views bounds deletions too. The file may be on several of the
/// claimant's claims: every copy is purged, as one that stayed would keep the file. Media then deletes it
/// (ClaimEvidencePurged), and the audit says who, when and why, of which claim, and which file by its id and kind, never
/// what the file showed.
/// </summary>
/// <remarks>
/// Locks, in the module's order (design ST-050 §5): the claimant, the claims by id, then the evidence by id. An attach
/// takes the same claimant lock, so no copy is added meanwhile. The file and the claimant are read before the locks,
/// which is safe only while nothing changes either on an evidence row. A decision locks the claim rows, so the two take
/// turns, and the claim's new version refuses a decision made on the page as it was. The retention job waits for nobody
/// (BUG-022), and a view that holds a row FOR SHARE takes only its staff member's lock after it: no cycle (CS-45).
/// </remarks>
public sealed class StaffEvidenceDeletion(IDbConnectionFactory database, DecisionDependencies dependencies)
{
    private const string ClaimAggregate = "Claim";

    public async Task<Result<CaseDto>> DeleteAsync(StaffCaller caller, EvidenceRef target,
        DeleteEvidenceRequest request, CancellationToken ct)
    {
        if (request.ReasonCode != EvidencePurgeReasons.ShowsAadhaar)
            return Result<CaseDto>.Fail(VerificationErrors.Validation(
                $"reasonCode must be {EvidencePurgeReasons.ShowsAadhaar}."));
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new CaseActionScope(connection, transaction, caller.UserId, dependencies);
            if (await FindFileAsync(scope, target, ct) is not { } file)
                return Result<CaseDto>.Fail(VerificationErrors.EvidenceNotFound);
            await ProviderLocks.LockClaimantAsync(connection, transaction, file.ClaimantId, ct);
            var copies = await LockCopiesAsync(scope, file.MediaAssetId, ct);
            if (await ProblemOfAsync(scope, target, copies, ct) is { } problem) return Result<CaseDto>.Fail(problem);
            await PurgeAsync(scope, file, copies.Where(copy => !copy.IsPurged).ToList(), ct);
            await transaction.CommitAsync(ct);
        }
        return await dependencies.Cases.GetAsync(caller.UserId, target.CaseId, ct);
    }

    /// <summary>
    /// DEC-128: true when a kind of evidence that a claim needs has nothing left but files that staff deleted. Read by
    /// an approval under the claim's lock, which a deletion takes too. A file that the claimant sent since counts.
    /// </summary>
    internal static async Task<bool> LeftAGapAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid claimId, CancellationToken ct)
    {
        var files = (await connection.QueryAsync<(string EvidenceType, bool IsDeleted)>(new CommandDefinition("""
            SELECT evidence_type, purged_at IS NOT NULL FROM provider.claim_evidence
            WHERE claim_id = @claimId AND (purged_at IS NULL OR purge_reason IS NOT NULL)
            """, new { claimId }, transaction, cancellationToken: ct))).ToList();
        // As at the submission: a work photo can't stand in for the photo of a shop that is on record (ST-120).
        var needsShopPhoto = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"SELECT {EvidenceRules.NeedsShopPhotoSql} FROM provider.claims claim WHERE claim.id = @claimId",
            new { claimId }, transaction, cancellationToken: ct));
        return EvidenceRules.RequiredFor(needsShopPhoto).Any(group =>
        {
            var ofKind = files.Where(file => group.AnyOf.Contains(file.EvidenceType)).ToList();
            return ofKind.Count > 0 && ofKind.All(file => file.IsDeleted);
        });
    }

    /// <summary>The file and its claimant, read without a lock; neither ever changes on an evidence row.</summary>
    private static Task<FoundFile?> FindFileAsync(CaseActionScope scope, EvidenceRef target, CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<FoundFile>(new CommandDefinition("""
            SELECT evidence.media_asset_id AS mediaAssetId, claim.claimant_user_id AS claimantId
            FROM provider.verification_cases review
            JOIN provider.claims claim ON claim.id = review.claim_id
            JOIN provider.claim_evidence evidence ON evidence.claim_id = claim.id
            WHERE review.id = @CaseId AND evidence.id = @EvidenceId AND evidence.media_asset_id IS NOT NULL
            """, new { target.CaseId, target.EvidenceId }, scope.Transaction, cancellationToken: ct));

    /// <summary>Every claim that holds the file, then its evidence row on each, both locked in id order.</summary>
    private static async Task<IReadOnlyList<FileCopy>> LockCopiesAsync(CaseActionScope scope, Guid mediaAssetId,
        CancellationToken ct)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            SELECT 1 FROM provider.claims
            WHERE id IN (SELECT claim_id FROM provider.claim_evidence WHERE media_asset_id = @mediaAssetId)
            ORDER BY id
            FOR UPDATE
            """, new { mediaAssetId }, scope.Transaction, cancellationToken: ct));
        return (await scope.Connection.QueryAsync<FileCopy>(new CommandDefinition("""
            SELECT evidence.id, evidence.evidence_type AS evidenceType, evidence.purged_at IS NOT NULL AS isPurged,
                   claim.id AS claimId, claim.claimant_user_id AS claimantId, claim.business_id AS businessId,
                   claim.conflict_group_id AS conflictGroupId
            FROM provider.claim_evidence evidence
            JOIN provider.claims claim ON claim.id = evidence.claim_id
            WHERE evidence.media_asset_id = @mediaAssetId
            ORDER BY evidence.id
            FOR UPDATE OF evidence
            """, new { mediaAssetId }, scope.Transaction, cancellationToken: ct))).ToList();
    }

    /// <summary>
    /// Who, then what: part of any claim that would lose the file, not only of this case, is a conflict of interest.
    /// </summary>
    private static async Task<Error?> ProblemOfAsync(CaseActionScope scope, EvidenceRef target,
        IReadOnlyList<FileCopy> copies, CancellationToken ct)
    {
        // The claimant may have taken the file back while this waited for their lock (API-40.19b).
        if (copies.SingleOrDefault(copy => copy.Id == target.EvidenceId) is not { } asked)
            return VerificationErrors.EvidenceNotFound;
        foreach (var copy in copies)
            if (await CaseParticipants.IsPartOfCaseAsync(scope.Connection, scope.Transaction,
                    scope.Dependencies.Staff,
                    (scope.Caller, new CaseSides(copy.ClaimantId, copy.ConflictGroupId, copy.BusinessId)), ct))
                return VerificationErrors.ConflictOfInterest;
        if (asked.IsPurged) return VerificationErrors.EvidencePurged;
        return await HasOpenedAsync(scope, target.EvidenceId, ct) ? null : EvidenceDeletionErrors.NotOpened;
    }

    private static Task<bool> HasOpenedAsync(CaseActionScope scope, Guid evidenceId, CancellationToken ct) =>
        scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.evidence_views
                           WHERE evidence_id = @evidenceId AND staff_user_id = @Caller AND used_at IS NOT NULL)
            """, new { evidenceId, scope.Caller }, scope.Transaction, cancellationToken: ct));

    private static async Task PurgeAsync(CaseActionScope scope, FoundFile file, IReadOnlyList<FileCopy> copies,
        CancellationToken ct)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claim_evidence
            SET purged_at = now(), purge_reason = @reason, reference_ciphertext = NULL, key_version = NULL
            WHERE id = ANY(@evidenceIds);
            -- The trigger raises the version: a decision made on the page as it was is then refused (API-01.3).
            UPDATE provider.claims SET updated_at = now() WHERE id = ANY(@claimIds);
            """, new
        {
            reason = EvidencePurgeReasons.ShowsAadhaar, evidenceIds = copies.Select(copy => copy.Id).ToArray(),
            claimIds = copies.Select(copy => copy.ClaimId).ToArray()
        }, scope.Transaction, cancellationToken: ct));
        var correlationId = scope.Dependencies.Actors.CurrentCorrelationId();
        foreach (var copy in copies)
            await scope.Dependencies.Audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(
                AuditActions.EvidenceDeleted, AuditCategories.Privacy, AuditTargets.Evidence, copy.Id,
                scope.Dependencies.Actors.CurrentUser(scope.Caller), correlationId)
            {
                BusinessId = copy.BusinessId, ReasonCode = EvidencePurgeReasons.ShowsAadhaar,
                Diff = new { claimId = copy.ClaimId, kind = copy.EvidenceType, mediaAssetId = file.MediaAssetId }
            }, ct);
        await scope.Dependencies.Outbox.WriteAsync(scope.Connection, scope.Transaction,
            ProviderEvents.ClaimEvidencePurged, ClaimAggregate, file.ClaimantId,
            new ClaimEvidencePurgedPayload(file.ClaimantId, [file.MediaAssetId]), correlationId, scope.Caller);
    }

    private sealed record FoundFile(Guid MediaAssetId, Guid ClaimantId);

    private sealed record FileCopy(Guid Id, string EvidenceType, bool IsPurged, Guid ClaimId, Guid ClaimantId,
        Guid BusinessId, Guid? ConflictGroupId);
}
