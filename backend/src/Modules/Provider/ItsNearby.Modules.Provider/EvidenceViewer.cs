using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A view's answer: either the decrypted reference, or a one-use view id for the file.</summary>
public sealed record EvidenceViewDto(string? Reference, Guid? ViewId, DateTimeOffset? ExpiresAt);

/// <summary>POST …/view: <c>reveal = "reference"</c> for the GSTIN-style reference, else the file.</summary>
public sealed record ViewEvidenceRequest(string? Reveal);

/// <summary>
/// The staff evidence viewer (UX-AD-04, OPS-01.2; ST-052 design §5; security review ST-052 S-1, S-3). Opening a
/// file takes two calls: <see cref="ViewAsync"/> checks the case, counts the hour's views, writes
/// <c>EVIDENCE_VIEWED</c> and returns a view bound to the staff member's session for 60 s; <see cref="OpenAsync"/>
/// uses that view once and streams the bytes. No storage URL ever leaves the server.
/// </summary>
public sealed class EvidenceViewer(IDbConnectionFactory database, IStaffQueries staff,
    EvidenceViewerDependencies dependencies, ILogger<EvidenceViewer> logger)
{
    public const string RevealReference = "reference";
    public static readonly TimeSpan ViewLifetime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ViewRowsKept = TimeSpan.FromDays(1);

    public async Task<Result<EvidenceViewDto>> ViewAsync(StaffCaller caller, EvidenceRef target,
        ViewEvidenceRequest request, CancellationToken ct)
    {
        if (request.Reveal is not (null or RevealReference))
            return Result<EvidenceViewDto>.Fail(VerificationErrors.Validation("reveal must be reference or absent."));
        var isReference = request.Reveal == RevealReference;
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new ViewScope(connection, transaction, caller);
        var evidence = await FindAsync(scope, target, ct);
        if (await ProblemOfAsync(scope, evidence, isReference, ct) is { } problem)
            return Result<EvidenceViewDto>.Fail(problem);
        if (!await WithinHourlyLimitAsync(scope, ct))
            return Result<EvidenceViewDto>.Fail(VerificationErrors.TooManyViews);

        await WriteAuditAsync(scope, evidence!, isReference, ct);
        var view = await CreateViewAsync(scope, evidence!.Id, isReference, ct);
        var answer = isReference ? new EvidenceViewDto(DecryptReference(evidence), null, null) : view;
        await transaction.CommitAsync(ct);
        return Result<EvidenceViewDto>.Ok(answer);
    }

    /// <summary>
    /// Uses a view once and opens the file. The view must be the caller's, from the same session, unused and not
    /// expired, and the evidence still on a case and not purged; anything else is the same 404.
    /// The view is spent before storage is read, on purpose: if storage then fails, the staff member makes a new
    /// view (it still counts toward the hourly limit). Marking it used only after the read would let two requests
    /// both stream the file for one audited view (security review ST-052 S-1, S-3).
    /// </summary>
    public async Task<Result<StoredEvidenceFile>> OpenAsync(StaffCaller caller, EvidenceRef target, Guid viewId,
        CancellationToken ct)
    {
        Guid? mediaId;
        await using (var connection = await database.OpenAsync(ct))
        {
            mediaId = await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
                UPDATE provider.evidence_views opened SET used_at = @now
                FROM provider.claim_evidence evidence
                JOIN provider.verification_cases review ON review.claim_id = evidence.claim_id
                WHERE opened.id = @viewId AND opened.evidence_id = evidence.id AND evidence.id = @EvidenceId
                  AND review.id = @CaseId AND opened.staff_user_id = @UserId AND opened.session_id = @SessionId
                  AND opened.used_at IS NULL AND opened.expires_at > @now AND evidence.purged_at IS NULL
                RETURNING evidence.media_asset_id
                """, new
            {
                viewId, target.EvidenceId, target.CaseId, caller.UserId, caller.SessionId,
                now = dependencies.Clock.UtcNow.UtcDateTime
            }, cancellationToken: ct));
        }
        if (mediaId is not { } found) return Result<StoredEvidenceFile>.Fail(VerificationErrors.ViewExpired);
        var file = await dependencies.Files.OpenAsync(found, ct);
        return file is null
            ? Result<StoredEvidenceFile>.Fail(VerificationErrors.EvidenceNotFound)
            : Result<StoredEvidenceFile>.Ok(file);
    }

    // Security ST-053 S-39: FOR SHARE keeps the claimant's removal (API-40.19b) waiting until this view commits, and
    // makes this view wait for a removal in flight, which it then finds gone (404). After it, a view takes only its
    // staff member's advisory lock, never the claimant lock or claim row the removal holds, so no cycle (CS-45).
    private static Task<ViewedEvidence?> FindAsync(ViewScope scope, EvidenceRef target, CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<ViewedEvidence>(new CommandDefinition("""
            SELECT evidence.id, evidence.evidence_type AS evidenceType, evidence.media_asset_id AS mediaAssetId,
                   evidence.reference_ciphertext AS referenceCiphertext, evidence.key_version AS keyVersion,
                   (evidence.purged_at IS NOT NULL) AS isPurged, claim.id AS claimId,
                   claim.claimant_user_id AS claimantId, claim.conflict_group_id AS conflictGroupId,
                   claim.business_id AS businessId
            FROM provider.verification_cases review
            JOIN provider.claims claim ON claim.id = review.claim_id
            JOIN provider.claim_evidence evidence ON evidence.claim_id = claim.id
            WHERE review.id = @CaseId AND evidence.id = @EvidenceId
            FOR SHARE OF evidence
            """, new { target.CaseId, target.EvidenceId }, scope.Transaction, cancellationToken: ct));

    private async Task<Error?> ProblemOfAsync(ViewScope scope, ViewedEvidence? evidence, bool isReference,
        CancellationToken ct)
    {
        if (evidence is null) return VerificationErrors.EvidenceNotFound;
        var sides = new CaseSides(evidence.ClaimantId, evidence.ConflictGroupId, evidence.BusinessId);
        if (await CaseParticipants.IsPartOfCaseAsync(scope.Connection, scope.Transaction, staff,
                (scope.Caller.UserId, sides), ct))
            return VerificationErrors.ConflictOfInterest;
        if (evidence.IsPurged) return VerificationErrors.EvidencePurged;
        var hasWhatIsAsked = isReference ? evidence.ReferenceCiphertext is not null : evidence.MediaAssetId is not null;
        return hasWhatIsAsked ? null : VerificationErrors.EvidenceNotFound;
    }

    /// <summary>
    /// Security S-3: under the staff member's lock, so two tabs can't both take the last view of the hour. Rows a
    /// day old are deleted here: nothing else reads them.
    /// </summary>
    private async Task<bool> WithinHourlyLimitAsync(ViewScope scope, CancellationToken ct)
    {
        await ProviderLocks.LockStaffEvidenceViewsAsync(scope.Connection, scope.Transaction, scope.Caller.UserId, ct);
        var now = dependencies.Clock.UtcNow;
        var viewsThisHour = await scope.Connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            DELETE FROM provider.evidence_views WHERE staff_user_id = @UserId AND created_at < @dayAgo;
            SELECT count(*)::int FROM provider.evidence_views
            WHERE staff_user_id = @UserId AND created_at > @hourAgo;
            """, new
        {
            scope.Caller.UserId, dayAgo = (now - ViewRowsKept).UtcDateTime, hourAgo = now.AddHours(-1).UtcDateTime
        }, scope.Transaction, cancellationToken: ct));
        if (viewsThisHour < dependencies.Review.EvidenceViewsPerHour) return true;
        logger.LogError("Staff member {StaffUserId} reached the limit of {Limit} evidence views in an hour",
            scope.Caller.UserId, dependencies.Review.EvidenceViewsPerHour);
        return false;
    }

    /// <summary>Every view is a row, so a reference counts toward the hour too (S-3); a reference's is used.</summary>
    private async Task<EvidenceViewDto> CreateViewAsync(ViewScope scope, Guid evidenceId, bool isUsed,
        CancellationToken ct)
    {
        var now = dependencies.Clock.UtcNow;
        var view = new EvidenceViewDto(null, dependencies.Ids.NewId(), now + ViewLifetime);
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.evidence_views
              (id, evidence_id, staff_user_id, session_id, created_at, expires_at, used_at)
            VALUES (@ViewId, @evidenceId, @UserId, @SessionId, @now, @ExpiresAt, CASE WHEN @isUsed THEN @now END)
            """, new
        {
            view.ViewId, evidenceId, scope.Caller.UserId, scope.Caller.SessionId, now = now.UtcDateTime,
            ExpiresAt = view.ExpiresAt!.Value.UtcDateTime, isUsed
        }, scope.Transaction, cancellationToken: ct));
        return view;
    }

    private string DecryptReference(ViewedEvidence evidence) =>
        dependencies.Encryptor.Decrypt(new EncryptedValue(evidence.ReferenceCiphertext!, evidence.KeyVersion!.Value),
            ClaimEvidenceService.ReferenceAssociatedData(evidence.Id));

    private Task WriteAuditAsync(ViewScope scope, ViewedEvidence evidence, bool isReference, CancellationToken ct) =>
        dependencies.Audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(
            AuditActions.EvidenceViewed, AuditCategories.Privacy, AuditTargets.Evidence, evidence.Id,
            dependencies.Actors.CurrentUser(scope.Caller.UserId), dependencies.Actors.CurrentCorrelationId())
        {
            BusinessId = evidence.BusinessId,
            Diff = new
            {
                claimId = evidence.ClaimId, kind = evidence.EvidenceType,
                reveal = isReference ? "REFERENCE" : "FILE"
            }
        }, ct);

    private sealed record ViewScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, StaffCaller Caller);

    private sealed record ViewedEvidence(Guid Id, string EvidenceType, Guid? MediaAssetId,
        byte[]? ReferenceCiphertext, short? KeyVersion, bool IsPurged, Guid ClaimId, Guid ClaimantId,
        Guid? ConflictGroupId, Guid BusinessId);
}

/// <summary>Which evidence of which case.</summary>
public sealed record EvidenceRef(Guid CaseId, Guid EvidenceId);

/// <summary>What <see cref="EvidenceViewer"/> needs besides its stores (CS-13: four parameters at most).</summary>
public sealed record EvidenceViewerDependencies(IIdGenerator Ids, IClock Clock, ClaimReviewOptions Review,
    FieldEncryptor Encryptor, IAuditLog Audit, IAuditActors Actors, IStoredEvidence Files);
