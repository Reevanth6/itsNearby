using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// ST-050 slice 2b: evidence on a claim (API-40.19) and its submission (API-40.20, PROV-02, PROV-03.3, PROV-03.5).
/// Files come from the Media module's contract and must be the claimant's own, scanned clean (design §6); a GSTIN is
/// stored encrypted, bound to its row and column, and never returned.
/// </summary>
public sealed class ClaimEvidenceService(IDbConnectionFactory database, IMediaAssetLookup media,
    FieldEncryptor encryptor, OutboxWriter outbox, ClaimEvidenceDependencies dependencies)
{
    private const string ClaimAggregate = "Claim";
    private const string ClaimEvidencePurpose = "CLAIM_EVIDENCE";
    private const string ReadyStatus = "READY";
    private const string NotMeasuredBand = "NOT_MEASURED";

    /// <summary>
    /// Claims a claimant may still add evidence to: before submit, and when asked for more (slice 3).
    /// </summary>
    private static readonly string[] EditableStatuses = [ClaimStatuses.Draft, ClaimStatuses.InfoRequested];

    /// <summary>Claims under review that a new claim on the same business conflicts with (PROV-03.3).</summary>
    private static readonly string[] PendingStatuses =
        [ClaimStatuses.Submitted, ClaimStatuses.InReview, ClaimStatuses.InfoRequested, ClaimStatuses.Appealed];

    private readonly IIdGenerator ids = dependencies.Ids;
    private readonly IClock clock = dependencies.Clock;

    /// <summary>
    /// API-40.19. Media deletes a claim evidence file in two cases, each under the claimant lock this attach takes:
    /// a file no claim holds (security review S-11, Media marks it deleted under the lock), and one whose every
    /// evidence row the retention job purged (OD-11, Media deletes it later). So the file is checked, through
    /// Media's contract, only once this transaction holds the lock, and a file with a purged row is refused.
    /// </summary>
    public async Task<Result<ClaimEvidenceDto>> AttachAsync(Guid caller, Guid claimId, AttachEvidenceRequest request,
        CancellationToken ct)
    {
        if (RequestProblem(request) is { } problem) return Result<ClaimEvidenceDto>.Fail(problem);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Claimant, then claim row (the order of every claim path). The claimant lock orders this attach against
        // Media's deletions of the same file; the claim row, against another attach's count and duplicate check.
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        var asset = await media.FindOwnedAsync(connection, transaction, caller, request.MediaAssetId!.Value, ct);
        if (asset is null) return Result<ClaimEvidenceDto>.Fail(ProviderErrors.NotFound);
        if (asset.Purpose != ClaimEvidencePurpose || asset.ProcessingStatus != ReadyStatus
            || !EvidenceTypes.AcceptsMimeType(request.EvidenceType!, asset.MimeType))
            return Result<ClaimEvidenceDto>.Fail(ProviderErrors.EvidenceNotReady);
        var claim = await connection.QuerySingleOrDefaultAsync<EditableClaim>(new CommandDefinition("""
            SELECT status, business_id AS businessId FROM provider.claims
            WHERE id = @claimId AND claimant_user_id = @caller FOR UPDATE
            """, new { claimId, caller }, transaction, cancellationToken: ct));
        if (claim is null) return Result<ClaimEvidenceDto>.Fail(ProviderErrors.NotFound);
        var (status, businessId) = claim;
        if (!EditableStatuses.Contains(status)) return Result<ClaimEvidenceDto>.Fail(ProviderErrors.InvalidTransition);
        if (await ClaimEvidenceRetentionJob.IsPurgedAsync(connection, transaction, asset.Id, ct))
            return Result<ClaimEvidenceDto>.Fail(ProviderErrors.EvidenceNotReady);
        if (await AttachProblemAsync(connection, transaction, claimId, asset.Id, ct) is { } conflict)
            return Result<ClaimEvidenceDto>.Fail(conflict);

        var evidence = new ClaimEvidenceDto(ids.NewId(), request.EvidenceType!, "SUBMITTED",
            request.Reference is not null, clock.UtcNow);
        var reference = request.Reference is { } gstin
            ? encryptor.Encrypt(gstin.Trim().ToUpperInvariant(), ReferenceAssociatedData(evidence.Id))
            : null;
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claim_evidence (id, claim_id, evidence_type, media_asset_id, reference_ciphertext,
              key_version, geotag_band, created_at)
            VALUES (@id, @claimId, @evidenceType, @mediaAssetId, @ciphertext, @keyVersion, @geotagBand, @createdAt)
            """, new
        {
            id = evidence.Id, claimId, evidenceType = evidence.EvidenceType, mediaAssetId = asset.Id,
            ciphertext = reference?.Ciphertext, keyVersion = reference?.KeyVersion,
            geotagBand = GeotagBandOf(evidence.EvidenceType, asset, businessId),
            createdAt = evidence.CreatedAt.UtcDateTime
        }, transaction, cancellationToken: ct));
        await dependencies.Audit.WriteAsync(connection, transaction, caller,
            new ClaimAuditSubject(AuditActions.EvidenceAttached, AuditTargets.Evidence, evidence.Id, businessId)
            {
                Diff = new { claimId, kind = evidence.EvidenceType, mediaAssetId = asset.Id }
            }, ct);
        await transaction.CommitAsync(ct);
        return Result<ClaimEvidenceDto>.Ok(evidence);
    }

    /// <summary>
    /// A storefront photo's geotag band (ST-052 slice 4, design §19 step 3): the scan's band only when it was measured
    /// against this claim's business, so a photo uploaded naming another business shows nothing misleading.
    /// </summary>
    private static string? GeotagBandOf(string evidenceType, MediaAssetSummary asset, Guid businessId)
    {
        if (evidenceType != EvidenceTypes.StorefrontPhoto || asset.GeotagBand is not { } band) return null;
        return asset.GeotagBusinessId == businessId ? band : NotMeasuredBand;
    }

    /// <summary>
    /// API-40.20 submit. Locks, in the module's order (design §5): the claimant, then the business, then the claim
    /// rows. A second pending claim on the business joins the first one's conflict group, and every case in the group
    /// moves to the CONFLICT queue (PROV-03.3). The status, its history, the case and ClaimSubmitted commit together.
    /// </summary>
    public async Task<Result<ClaimDto>> SubmitAsync(Guid caller, Guid claimId, Guid correlationId,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var target = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT business_id FROM provider.claims WHERE id = @claimId AND claimant_user_id = @caller",
            new { claimId, caller }, transaction, cancellationToken: ct));
        if (target is not { } businessId) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        await ProviderLocks.LockBusinessAsync(connection, transaction, businessId, ct);

        var claim = await connection.QuerySingleAsync<SubmittedClaim>(new CommandDefinition("""
            SELECT status, claim_type AS claimType FROM provider.claims WHERE id = @claimId FOR UPDATE
            """, new { claimId }, transaction, cancellationToken: ct));
        if (!ClaimStateMachine.CanMove(claim.Status, ClaimStatuses.Submitted, ClaimActor.Claimant))
            return Result<ClaimDto>.Fail(ProviderErrors.InvalidTransition);
        var attachedTypes = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT evidence_type FROM provider.claim_evidence WHERE claim_id = @claimId",
            new { claimId }, transaction, cancellationToken: ct))).ToList();
        if (!EvidenceRules.AreMetBy(attachedTypes)) return Result<ClaimDto>.Fail(ProviderErrors.EvidenceRequired);

        var scope = new SubmitScope(connection, transaction, caller, claimId, businessId);
        var conflictGroupId = await GroupConflictsAsync(scope, ct);
        var queue = conflictGroupId is not null ? CaseQueues.Conflict
            : await IsHighRiskAsync(scope, attachedTypes, ct) ? CaseQueues.HighRisk : CaseQueues.Standard;
        await RecordSubmissionAsync(scope, claim.Status, (conflictGroupId, queue), ct);
        await outbox.WriteAsync(connection, transaction, ProviderEvents.ClaimSubmitted, ClaimAggregate, claimId,
            new ClaimSubmittedPayload(claimId, businessId, claim.ClaimType, conflictGroupId), correlationId,
            actorUserId: caller);
        await dependencies.Audit.WriteAsync(connection, transaction, caller,
            new ClaimAuditSubject(AuditActions.ClaimSubmitted, AuditTargets.Claim, claimId, businessId)
            {
                Diff = new { from = claim.Status, to = ClaimStatuses.Submitted, claimType = claim.ClaimType }
            }, ct);
        await transaction.CommitAsync(ct);
        return Result<ClaimDto>.Ok(
            (await ClaimService.ReadAsync(connection, caller, claimId, dependencies.Review, ct))!);
    }

    /// <summary>The conflict group this claim joins, or null when no other claim on the business is pending.</summary>
    private async Task<Guid?> GroupConflictsAsync(SubmitScope scope, CancellationToken ct)
    {
        var pending = (await scope.Connection.QueryAsync<PendingClaim>(new CommandDefinition("""
            SELECT id, conflict_group_id AS conflictGroupId FROM provider.claims
            WHERE business_id = @businessId AND id <> @claimId AND status = ANY(@pendingStatuses)
            ORDER BY id
            FOR UPDATE
            """, new { scope.BusinessId, scope.ClaimId, pendingStatuses = PendingStatuses }, scope.Transaction,
            cancellationToken: ct))).ToList();
        if (pending.Count == 0) return null;

        var groupId = pending.Select(claim => claim.ConflictGroupId).FirstOrDefault(id => id is not null)
                      ?? ids.NewId();
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims
            SET conflict_group_id = @groupId, updated_at = now(), version = version + 1
            WHERE id = ANY(@claimIds);
            UPDATE provider.verification_cases
            SET queue = 'CONFLICT', updated_at = now(), version = version + 1
            WHERE claim_id = ANY(@claimIds) AND status NOT IN ('DECIDED','CLOSED') AND queue <> 'CONFLICT';
            """, new { groupId, claimIds = pending.Select(claim => claim.Id).ToArray() }, scope.Transaction,
            cancellationToken: ct));
        return groupId;
    }

    /// <summary>
    /// Security review ST-052 S-2: a claim on someone else's published listing with no phone proof, or on a draft
    /// made despite a duplicate warning, is decided by a platform admin (HIGH_RISK).
    /// </summary>
    private static async Task<bool> IsHighRiskAsync(SubmitScope scope, IReadOnlyList<string> attachedTypes,
        CancellationToken ct)
    {
        var business = await scope.Connection.QuerySingleAsync<RoutedBusiness>(new CommandDefinition("""
            SELECT publication_status AS publicationStatus, created_by AS createdBy,
                   duplicate_acknowledged_at AS duplicateAcknowledgedAt
            FROM provider.businesses WHERE id = @BusinessId
            """, new { scope.BusinessId }, scope.Transaction, cancellationToken: ct));
        var isSomeoneElsesListing = business.PublicationStatus == "PUBLISHED" && business.CreatedBy != scope.Caller
                                    && !attachedTypes.Contains("BUSINESS_PHONE_OTP");
        return isSomeoneElsesListing || business.DuplicateAcknowledgedAt is not null;
    }

    private async Task RecordSubmissionAsync(SubmitScope scope, string fromStatus,
        (Guid? ConflictGroupId, string Queue) routing, CancellationToken ct)
    {
        var conflictGroupId = routing.ConflictGroupId;
        var now = clock.UtcNow;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims
            SET status = 'SUBMITTED', submitted_at = @now, conflict_group_id = @conflictGroupId,
                updated_at = @now, version = version + 1
            WHERE id = @claimId;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id)
            VALUES (@historyId, @claimId, @fromStatus, 'SUBMITTED', @caller);
            INSERT INTO provider.verification_cases (id, claim_id, queue, sla_due_at, created_at, updated_at)
            VALUES (@caseId, @claimId, @queue, @slaDueAt, @now, @now);
            """, new
        {
            scope.ClaimId, scope.Caller, fromStatus, conflictGroupId, now = now.UtcDateTime,
            historyId = ids.NewId(), caseId = ids.NewId(),
            queue = routing.Queue,
            slaDueAt = AddBusinessDays(now, dependencies.Review.DecisionBusinessDays).UtcDateTime
        }, scope.Transaction, cancellationToken: ct));
    }

    private static async Task<Error?> AttachProblemAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid claimId, Guid mediaId, CancellationToken ct)
    {
        var attached = await connection.QuerySingleAsync<AttachedCount>(new CommandDefinition("""
            SELECT count(*) AS total, count(*) FILTER (WHERE media_asset_id = @mediaId) AS sameFile
            FROM provider.claim_evidence WHERE claim_id = @claimId
            """, new { claimId, mediaId }, transaction, cancellationToken: ct));
        if (attached.SameFile > 0) return ProviderErrors.EvidenceAttached;
        return attached.Total >= EvidenceRules.MaximumPerClaim ? ProviderErrors.EvidenceLimit : null;
    }

    private static Error? RequestProblem(AttachEvidenceRequest request)
    {
        if (request.EvidenceType is not { } type || !EvidenceTypes.Attachable.Contains(type))
            return ProviderErrors.Validation(
                $"evidenceType must be one of {string.Join(", ", EvidenceTypes.Attachable.Order())}.");
        if (request.MediaAssetId is null) return ProviderErrors.Validation("mediaAssetId is required.");
        if (request.Reference is not { } reference) return null;
        if (type != EvidenceTypes.GstCertificate)
            return ProviderErrors.Validation("A reference is given only with a GST_CERTIFICATE.");
        return Gstin.IsValid(reference.Trim().ToUpperInvariant())
            ? null
            : ProviderErrors.Validation("reference must be a 15-character GSTIN.");
    }

    /// <summary>Binds a GSTIN's ciphertext to its row and column (DB-00.9).</summary>
    public static string ReferenceAssociatedData(Guid evidenceId) =>
        $"provider.claim_evidence:{evidenceId}:reference_ciphertext";

    /// <summary>Whole days later, skipping Saturdays and Sundays. Holidays are not counted out (OD-09).</summary>
    public static DateTimeOffset AddBusinessDays(DateTimeOffset start, int businessDays)
    {
        var due = start;
        for (var added = 0; added < businessDays;)
        {
            due = due.AddDays(1);
            if (due.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) added++;
        }
        return due;
    }

    private sealed record SubmitScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
        Guid ClaimId, Guid BusinessId);

    private sealed record EditableClaim(string Status, Guid BusinessId);

    private sealed record SubmittedClaim(string Status, string ClaimType);

    private sealed record PendingClaim(Guid Id, Guid? ConflictGroupId);

    private sealed record AttachedCount(long Total, long SameFile);
}

/// <summary>The claim review settings ("Provider:Claims").</summary>
public sealed class ClaimReviewOptions
{
    public const string Section = "Provider:Claims";

    /// <summary>PROV-03.5 PROVISIONAL (OD-09): a first decision within 3 business days.</summary>
    public int DecisionBusinessDays { get; set; } = 3;

    /// <summary>PROV-03.2 PROVISIONAL: an appeal within 30 days of the rejection.</summary>
    public int AppealWindowDays { get; set; } = 30;

    /// <summary>SM-02 PROVISIONAL: an information request unanswered for 14 days expires the claim.</summary>
    public int InfoRequestDays { get; set; } = 14;

    /// <summary>OD-11 PROVISIONAL: evidence is kept 1 year after a rejection.</summary>
    public int RejectedRetentionDays { get; set; } = 365;

    /// <summary>OD-11 PROVISIONAL: 3 years after an approval (also when it is later revoked).</summary>
    public int ApprovedRetentionDays { get; set; } = 1095;

    /// <summary>
    /// PROV-02.3 PROVISIONAL, 1 year after a decision: OD-11 names no time for a claim withdrawn or expired with no
    /// decision, so it takes a rejection's year (DEC-035).
    /// </summary>
    public int ClosedRetentionDays { get; set; } = 365;

    /// <summary>Security review ST-052 S-3 (PROVISIONAL): evidence a staff member may open in an hour.</summary>
    public int EvidenceViewsPerHour { get; set; } = 60;

    public static ClaimReviewOptions From(IConfiguration configuration)
    {
        var options = new ClaimReviewOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.DecisionBusinessDays <= 0 || options.AppealWindowDays <= 0 || options.InfoRequestDays <= 0
            || options.ApprovedRetentionDays <= 0 || options.ClosedRetentionDays <= 0
            || options.EvidenceViewsPerHour <= 0)
            throw new InvalidOperationException($"{Section}:DecisionBusinessDays, AppealWindowDays, InfoRequestDays, "
                + "ApprovedRetentionDays, ClosedRetentionDays and EvidenceViewsPerHour must be greater than 0.");
        // An appeal reopens a rejected claim: its evidence must outlive the window (PROV-03.2).
        if (options.RejectedRetentionDays <= options.AppealWindowDays)
            throw new InvalidOperationException(
                $"{Section}:RejectedRetentionDays must be greater than AppealWindowDays.");
        return options;
    }
}

/// <summary>
/// What <see cref="ClaimEvidenceService"/> needs besides its stores (CS-13: four parameters at most).
/// </summary>
public sealed record ClaimEvidenceDependencies(IIdGenerator Ids, IClock Clock, ClaimReviewOptions Review,
    ClaimAudit Audit);

internal sealed record RoutedBusiness(string PublicationStatus, Guid? CreatedBy, DateTime? DuplicateAcknowledgedAt);
