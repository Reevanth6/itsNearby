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
        var claim = await LockEditableClaimAsync(connection, transaction, caller, claimId, ct);
        if (claim is null) return Result<ClaimEvidenceDto>.Fail(ProviderErrors.NotFound);
        var businessId = claim.BusinessId;
        if (!EvidenceRules.IsOpenRound(claim.Status, claim.IsAppealable))
            return Result<ClaimEvidenceDto>.Fail(ProviderErrors.InvalidTransition);
        if (request.EvidenceType == EvidenceTypes.WorkPhoto && claim.NeedsShopPhoto)
            return Result<ClaimEvidenceDto>.Fail(ProviderErrors.WorkPhotoNotTaken);
        if (await ClaimEvidenceRetentionJob.IsPurgedAsync(connection, transaction, asset.Id, ct))
            return Result<ClaimEvidenceDto>.Fail(ProviderErrors.EvidenceNotReady);
        var target = new AttachTarget(claimId, asset.Id, claim.RoundStartedAt);
        if (await AttachProblemAsync(connection, transaction, target, ct) is { } conflict)
            return Result<ClaimEvidenceDto>.Fail(conflict);

        var evidenceId = ids.NewId();
        var reference = request.Reference is { } gstin
            ? encryptor.Encrypt(gstin.Trim().ToUpperInvariant(), ReferenceAssociatedData(evidenceId))
            : null;
        // The database's clock at the insert, after the claim lock (clock_timestamp, not the transaction's now()):
        // API-40.19b compares it with an information request's time, which is the database's too (ST-053 f0).
        var attachedAt = await connection.ExecuteScalarAsync<DateTime>(new CommandDefinition("""
            INSERT INTO provider.claim_evidence (id, claim_id, evidence_type, media_asset_id, reference_ciphertext,
              key_version, geotag_band, created_at)
            VALUES (@id, @claimId, @evidenceType, @mediaAssetId, @ciphertext, @keyVersion, @geotagBand,
                    clock_timestamp())
            RETURNING created_at
            """, new
        {
            id = evidenceId, claimId, evidenceType = request.EvidenceType, mediaAssetId = asset.Id,
            ciphertext = reference?.Ciphertext, keyVersion = reference?.KeyVersion,
            geotagBand = GeotagBandOf(request.EvidenceType!, asset, businessId)
        }, transaction, cancellationToken: ct));
        var evidence = new ClaimEvidenceDto(evidenceId, request.EvidenceType!, "SUBMITTED",
            request.Reference is not null, new DateTimeOffset(DateTime.SpecifyKind(attachedAt, DateTimeKind.Utc)));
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
    /// against this claim's business, so a photo uploaded naming another business shows nothing misleading. A work
    /// photo gets none: it would speak of someone's home (ST-120 design §3).
    /// </summary>
    private static string? GeotagBandOf(string evidenceType, MediaAssetSummary asset, Guid businessId)
    {
        if (evidenceType != EvidenceTypes.StorefrontPhoto || asset.GeotagBand is not { } band) return null;
        return asset.GeotagBusinessId == businessId ? band : GeotagBandCodes.NotMeasured;
    }

    /// <summary>
    /// API-40.20 submit. Locks, in the module's order (design §5): the claimant, then the business, then the claim
    /// rows. A second pending claim on the business joins the first one's conflict group, and every case in the group
    /// moves to the CONFLICT queue (PROV-03.3). The status, its history, the case and ClaimSubmitted commit together.
    /// </summary>
    public async Task<Result<ClaimDto>> SubmitAsync(Guid caller, Guid claimId, Guid correlationId,
        CancellationToken ct)
    {
        var closedCategories = await dependencies.ClosedCategories.ReadAsync(ct);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var target = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT business_id FROM provider.claims WHERE id = @claimId AND claimant_user_id = @caller",
            new { claimId, caller }, transaction, cancellationToken: ct));
        if (target is not { } businessId) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        await ProviderLocks.LockBusinessAsync(connection, transaction, businessId, ct);

        var claim = await connection.QuerySingleAsync<SubmittedClaim>(new CommandDefinition($"""
            SELECT claim.status, claim.claim_type AS claimType, {EvidenceRules.NeedsShopPhotoSql} AS needsShopPhoto
            FROM provider.claims claim WHERE claim.id = @claimId FOR UPDATE
            """, new { claimId }, transaction, cancellationToken: ct));
        if (!ClaimStateMachine.CanMove(claim.Status, ClaimStatuses.Submitted, ClaimActor.Claimant))
            return Result<ClaimDto>.Fail(ProviderErrors.InvalidTransition);
        // ST-064: opening the claim refused it already; this is for a category added or closed since.
        if (await closedCategories.RefusalOfBusinessAsync(connection, transaction, businessId, ct) is { } closed)
            return Result<ClaimDto>.Fail(closed);
        var attachedTypes = (await connection.QueryAsync<string>(new CommandDefinition(
            // A draft can hold a file that staff deleted through another claim of theirs (DEC-128).
            "SELECT evidence_type FROM provider.claim_evidence WHERE claim_id = @claimId AND purged_at IS NULL",
            new { claimId }, transaction, cancellationToken: ct))).ToList();
        if (!EvidenceRules.AreMetBy(attachedTypes, claim.NeedsShopPhoto))
            return Result<ClaimDto>.Fail(ProviderErrors.EvidenceRequired);

        var scope = new SubmitScope(connection, transaction, caller, claimId, businessId);
        var (conflictGroupId, queue) = await ClaimRouting.RouteAsync(
            new RoutedClaim(connection, transaction, caller, claimId, businessId), attachedTypes, ids, ct);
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
            (await ClaimService.ReadAsync(connection, null, caller, claimId, dependencies.Review, ct))!);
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

    /// <summary>
    /// The claim, locked after the claimant (the order of every claim path), with what decides whether a file may
    /// join it: its status, whether it can still be appealed, when its current round began (ST-093), and whether it
    /// takes no photo but the shop front's (ST-120).
    /// </summary>
    private Task<EditableClaim?> LockEditableClaimAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid caller, Guid claimId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<EditableClaim?>(new CommandDefinition($"""
            SELECT claim.status, claim.business_id AS businessId, {ClaimAppeals.IsAppealableSql} AS isAppealable,
                   {EvidenceRules.RoundStartedAtSql} AS roundStartedAt,
                   {EvidenceRules.NeedsShopPhotoSql} AS needsShopPhoto
            FROM provider.claims claim
            WHERE claim.id = @claimId AND claim.claimant_user_id = @caller
            FOR UPDATE OF claim
            """, new { claimId, caller, appealWindowDays = dependencies.Review.AppealWindowDays }, transaction,
            cancellationToken: ct));

    /// <summary>
    /// A file already on the claim (in any round) is refused; the limit counts the current round only: a draft's
    /// every file, a reply's or an appeal's since its round began, not one that was deleted (PROV-02.3, DEC-066). Counted under the claim lock,
    /// and the retention job never deletes rows, so the count holds until this commits.
    /// </summary>
    private static async Task<Error?> AttachProblemAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        AttachTarget target, CancellationToken ct)
    {
        var attached = await connection.QuerySingleAsync<AttachedCount>(new CommandDefinition("""
            SELECT count(*) FILTER (WHERE purged_at IS NULL AND (CAST(@roundStartedAt AS timestamptz) IS NULL
                                       OR created_at > @roundStartedAt)) AS inRound,
                   count(*) FILTER (WHERE media_asset_id = @mediaId) AS sameFile
            FROM provider.claim_evidence WHERE claim_id = @claimId
            """, new { target.ClaimId, target.MediaId, target.RoundStartedAt }, transaction,
            cancellationToken: ct));
        if (attached.SameFile > 0) return ProviderErrors.EvidenceAttached;
        return attached.InRound >= EvidenceRules.MaximumPerSubmission ? ProviderErrors.EvidenceLimit : null;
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

    private sealed record EditableClaim(string Status, Guid BusinessId, bool IsAppealable, DateTime? RoundStartedAt,
        bool NeedsShopPhoto);

    private sealed record AttachTarget(Guid ClaimId, Guid MediaId, DateTime? RoundStartedAt);

    private sealed record SubmittedClaim(string Status, string ClaimType, bool NeedsShopPhoto);

    private sealed record AttachedCount(long InRound, long SameFile);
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

    /// <summary>DEC-099 PROVISIONAL: a claim never sent in is closed 90 days after it was started.</summary>
    public int DraftDays { get; set; } = 90;

    /// <summary>
    /// ST-119 design §4.6 PROVISIONAL: what an owner prepared for their listing and neither used nor threw away is
    /// deleted 90 days after their claim was approved.
    /// </summary>
    public int UnusedListingDraftDays { get; set; } = 90;

    /// <summary>
    /// The shortest a claim's papers and words may be kept: the guard of migration 0079 refuses to blank a younger
    /// note, so a shorter period needs a migration (security review ST-116 S-3).
    /// </summary>
    private const int MinimumRetentionDays = 365;

    /// <summary>OD-11, DEC-099 PROVISIONAL: papers and words are kept 1 year after a rejection.</summary>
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
            || options.DraftDays <= 0 || options.EvidenceViewsPerHour <= 0 || options.UnusedListingDraftDays <= 0)
            throw new InvalidOperationException($"{Section}:DecisionBusinessDays, AppealWindowDays, InfoRequestDays, "
                + "DraftDays, EvidenceViewsPerHour and UnusedListingDraftDays must be greater than 0.");
        if (options.RejectedRetentionDays < MinimumRetentionDays || options.ApprovedRetentionDays < MinimumRetentionDays
            || options.ClosedRetentionDays < MinimumRetentionDays)
            throw new InvalidOperationException($"{Section}:RejectedRetentionDays, ApprovedRetentionDays and "
                + $"ClosedRetentionDays must be at least {MinimumRetentionDays}.");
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
    ClaimAudit Audit, ClosedCategories ClosedCategories);
