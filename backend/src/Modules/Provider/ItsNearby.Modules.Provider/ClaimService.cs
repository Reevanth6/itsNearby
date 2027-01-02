using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Claims on a business (API-40.18, 40.20 withdraw, 40.21; PROV-01.2–01.3, SM-02, INV-04). A claim gives its
/// claimant no right over the listing: approval is a moderator's (ST-052). Every claim read and write names the
/// claimant in the same statement that finds or locks the row, so another user's claim is simply not found
/// (security review ST-050 S-1).
/// </summary>
public sealed class ClaimService(IDbConnectionFactory database, IIdGenerator ids, ClaimReviewOptions review,
    ClaimAudit audit, ClosedCategories closedCategories)
{
    /// <summary>PROV-01.3: open claims a user may hold at once.</summary>
    public const int MaximumOpenClaims = 3;

    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    private const string NoteTooLong = "note must be at most 1000 characters.";
    private const int MaximumNoteLength = 1000;

    // A business the caller may claim or see a claim on: public, or the caller's own draft (design §3).
    private const string ClaimableBusinessSql = $"""
        SELECT business.id, business.display_name AS name, business.verification_status AS verificationStatus,
               business.management_status AS managementStatus,
               (business.publication_status = 'DRAFT') AS isOwnDraft
        FROM provider.businesses business
        WHERE business.id = @businessId AND business.archived_at IS NULL
          AND ((business.publication_status = 'PUBLISHED' AND business.operational_status <> 'SUSPENDED')
               OR (business.publication_status = 'DRAFT' AND business.created_by = @caller))
          AND {StarterListings.VisibleSql}
        """;

    /// <summary>API-40.18: a DRAFT claim on a business, at most one open per business and three in all.</summary>
    public async Task<Result<ClaimDto>> CreateAsync(Guid caller, CreateClaimRequest request, CancellationToken ct)
    {
        if (RequestProblem(request) is { } problem) return Result<ClaimDto>.Fail(problem);
        var closedCheck = await closedCategories.ReadAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Two creates by one user at once would both count 2 open claims; this makes the second wait (design §5).
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);

        var business = await connection.QuerySingleOrDefaultAsync<ClaimableBusiness>(new CommandDefinition(
            ClaimableBusinessSql, new { businessId = request.BusinessId, caller }, transaction,
            cancellationToken: ct));
        if (business is null) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        if (business.VerificationStatus == BusinessStatuses.Verified)
            return Result<ClaimDto>.Fail(ProviderErrors.TransferRequired);
        // ST-064: here, not only when it is sent in, so nobody uploads papers for a business we can't list yet.
        if (await closedCheck.RefusalOfBusinessAsync(connection, transaction, business.Id, ct) is { } closed)
            return Result<ClaimDto>.Fail(closed);
        var claimType = ClaimTypeFor(business);
        // ST-053 §28.1 A1: a client can't tell an unmanaged listing from another, so it may leave the type out and
        // the server's is taken; a type it does send must still be the one the business takes.
        if (request.ClaimType is not null && request.ClaimType != claimType)
            return Result<ClaimDto>.Fail(
                ProviderErrors.Validation($"claimType must be {claimType} for this business."));
        if (await OpenClaimProblemAsync(new ClaimantScope(connection, transaction, caller), business.Id, ct)
            is { } openProblem)
            return Result<ClaimDto>.Fail(openProblem);

        var claimId = ids.NewId();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, note)
            VALUES (@claimId, @businessId, @caller, @claimType, @relationship, @note)
            """, new
        {
            claimId, businessId = business.Id, caller, claimType, relationship = request.Relationship,
            note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim()
        }, transaction, cancellationToken: ct));
        await WriteHistoryAsync(new ClaimantScope(connection, transaction, caller),
            new ClaimMove(claimId, null, ClaimStatuses.Draft), ct);
        await audit.WriteAsync(connection, transaction, caller,
            new ClaimAuditSubject(AuditActions.ClaimCreated, AuditTargets.Claim, claimId, business.Id)
            {
                Diff = new { to = ClaimStatuses.Draft, claimType }
            }, ct);
        await transaction.CommitAsync(ct);

        return Result<ClaimDto>.Ok((await ReadAsync(connection, null, caller, claimId, review, ct))!);
    }

    /// <summary>API-40.21: one of the caller's claims, else 404.</summary>
    public async Task<Result<ClaimDto>> GetAsync(Guid caller, Guid claimId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await ReadAsync(connection, null, caller, claimId, review, ct) is { } claim
            ? Result<ClaimDto>.Ok(claim)
            : Result<ClaimDto>.Fail(ProviderErrors.NotFound);
    }

    /// <summary>API-40.21: the caller's claims, newest first, a page at a time (cursor: the last id seen).</summary>
    public async Task<Result<Page<ClaimSummaryDto>>> ListAsync(Guid caller, string? cursor, int? limit,
        CancellationToken ct)
    {
        Guid? before = null;
        if (cursor is not null)
        {
            if (!Guid.TryParse(cursor, out var parsed))
                return Result<Page<ClaimSummaryDto>>.Fail(new Error(ErrorCodes.InvalidCursor, "Unknown cursor.",
                    Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest));
            before = parsed;
        }
        var pageSize = Math.Clamp(limit ?? DefaultPageSize, 1, MaximumPageSize);

        await using var connection = await database.OpenAsync(ct);
        // `appealable` as the claim's read has it, so home lists only rejections that can still be appealed
        // (ST-053 slice c, UX U61).
        var rows = (await connection.QueryAsync<SummaryRow>(new CommandDefinition($"""
            SELECT claim.id, claim.status, claim.claim_type AS claimType, claim.business_id AS businessId,
                   business.display_name AS businessName, claim.created_at AS createdAt,
                   {ClaimAppeals.IsAppealableSql} AS appealable, {ClaimMessages.HasMessageSql} AS hasMessage
            FROM provider.claims claim
            JOIN provider.businesses business ON business.id = claim.business_id
            WHERE claim.claimant_user_id = @caller AND (@before::uuid IS NULL OR claim.id < @before)
            ORDER BY claim.id DESC
            LIMIT @take
            """, new
        {
            caller, before, take = pageSize + 1, appealWindowDays = review.AppealWindowDays,
            upheldReasons = ClaimMessages.UpheldReasons()
        }, cancellationToken: ct))).ToList();

        var items = rows.Take(pageSize).Select(row => new ClaimSummaryDto(row.Id, row.Status, row.ClaimType,
            new ClaimTargetDto(row.BusinessId, row.BusinessName), Utc(row.CreatedAt), row.Appealable, row.HasMessage))
            .ToList();
        var next = rows.Count > pageSize ? items[^1].Id.ToString() : null;
        return Result<Page<ClaimSummaryDto>>.Ok(new Page<ClaimSummaryDto>(items, next));
    }

    /// <summary>API-40.20 withdraw: the claimant ends an open claim before a decision (SM-02).</summary>
    public Task<Result<ClaimDto>> WithdrawAsync(Guid caller, Guid claimId, CancellationToken ct) =>
        MoveAsync(caller, new ClaimMove(claimId, null, ClaimStatuses.Withdrawn), ct);

    /// <summary>
    /// One claimant move: lock the caller's claim, check SM-02, update it and write its history, in one
    /// transaction. A move from a status that no longer allows it is 422.
    /// </summary>
    private async Task<Result<ClaimDto>> MoveAsync(Guid caller, ClaimMove move, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var claim = await connection.QuerySingleOrDefaultAsync<MovingClaim>(new CommandDefinition("""
            SELECT status, business_id AS businessId FROM provider.claims
            WHERE id = @claimId AND claimant_user_id = @caller FOR UPDATE
            """, new { claimId = move.ClaimId, caller }, transaction, cancellationToken: ct));
        if (claim is null) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        var status = claim.Status;
        if (!ClaimStateMachine.CanMove(status, move.To, ClaimActor.Claimant))
            return Result<ClaimDto>.Fail(ProviderErrors.InvalidTransition);

        // A withdrawn claim leaves the moderators' queue: its case, if it was submitted, closes with it. One that
        // wasn't loses its note now, and its papers with the next daily run (DEC-100).
        await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE provider.claims SET status = @to, {ClaimRetention.ForgetUnsentSql} WHERE id = @claimId;
            UPDATE provider.verification_cases SET status = 'CLOSED', updated_at = now(), version = version + 1
            WHERE claim_id = @claimId AND status <> 'CLOSED';
            """, new { to = move.To, claimId = move.ClaimId }, transaction, cancellationToken: ct));
        await WriteHistoryAsync(new ClaimantScope(connection, transaction, caller), move with { From = status }, ct);
        // Withdraw is the only claimant move here (SM-02).
        await audit.WriteAsync(connection, transaction, caller,
            new ClaimAuditSubject(AuditActions.ClaimWithdrawn, AuditTargets.Claim, move.ClaimId, claim.BusinessId)
            {
                Diff = new { from = status, to = move.To }
            }, ct);
        await transaction.CommitAsync(ct);

        return Result<ClaimDto>.Ok((await ReadAsync(connection, null, caller, move.ClaimId, review, ct))!);
    }

    private static Error? RequestProblem(CreateClaimRequest request)
    {
        if (request.ExternalPlaceId is not null)
            return ProviderErrors.Validation("Claims on external listings aren't available yet; give businessId.");
        if (request.BusinessId is null) return ProviderErrors.Validation("businessId is required.");
        if (request.Relationship is null || !ClaimRelationships.All.Contains(request.Relationship))
            return ProviderErrors.Validation("relationship must be OWNER or AUTHORIZED_REPRESENTATIVE.");
        return request.Note?.Trim().Length > MaximumNoteLength ? ProviderErrors.Validation(NoteTooLong) : null;
    }

    /// <summary>The claim type a business takes (API-40.18): own draft, an unmanaged listing, or any other.</summary>
    private static string ClaimTypeFor(ClaimableBusiness business) =>
        business.IsOwnDraft ? ClaimTypes.NewBusinessVerification
        : business.ManagementStatus == BusinessStatuses.Unmanaged ? ClaimTypes.ReclaimUnmanaged
        : ClaimTypes.ClaimExisting;

    private static Task<Error?> OpenClaimProblemAsync(ClaimantScope scope, Guid businessId, CancellationToken ct) =>
        OpenClaimProblemAsync(scope.Connection, scope.Transaction, scope.Caller, businessId, ct);

    /// <summary>PROV-01.3: one open claim per business and three in all. The caller holds the claimant lock.</summary>
    internal static async Task<Error?> OpenClaimProblemAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid caller, Guid businessId, CancellationToken ct)
    {
        var open = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT business_id FROM provider.claims
            WHERE claimant_user_id = @caller AND status = ANY(@openStatuses)
            """, new { caller, openStatuses = ClaimStatuses.Open.ToArray() }, transaction,
            cancellationToken: ct))).ToList();
        if (open.Contains(businessId)) return ProviderErrors.ClaimOpen;
        return open.Count >= MaximumOpenClaims ? ProviderErrors.TooManyOpenClaims : null;
    }

    private async Task WriteHistoryAsync(ClaimantScope scope, ClaimMove move, CancellationToken ct) =>
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id)
            VALUES (@id, @claimId, @from, @to, @caller)
            """, new
        {
            id = ids.NewId(), claimId = move.ClaimId, from = move.From, to = move.To, caller = scope.Caller
        },
            scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// The caller's claim as its page shows it, or null when it isn't theirs; in <paramref name="transaction"/>, or in
    /// none once a change has committed.
    /// </summary>
    internal static async Task<ClaimDto?> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid caller, Guid claimId, ClaimReviewOptions review, CancellationToken ct)
    {
        using var reader = await connection.QueryMultipleAsync(new CommandDefinition($"""
            SELECT claim.id, claim.status, claim.claim_type AS claimType, claim.relationship,
                   claim.business_id AS businessId, business.display_name AS businessName,
                   claim.decision_reason_code AS decisionReasonCode, claim.created_at AS createdAt,
                   {ClaimMessages.DecisionNoteSql} AS decisionNote,
                   {ClaimMessages.InfoRequestedSql} AS infoRequested,
                   {ClaimAppeals.IsAppealableSql} AS appealable,
                   {ClaimAppeals.AppealBySql} AS appealBy,
                   {ClaimAppeals.AppealClosedSql} AS appealClosedReason,
                   CASE WHEN claim.status = 'DRAFT' THEN
                     claim.created_at + make_interval(days => @draftDays) END AS submitBy,
                   CASE WHEN claim.status = 'INFO_REQUESTED' THEN
                     (SELECT max(history.occurred_at) FROM provider.claim_status_history history
                      WHERE history.claim_id = claim.id AND history.to_status = 'INFO_REQUESTED')
                     + make_interval(days => @infoRequestDays) END AS respondBy,
                   {EvidenceRules.NeedsShopPhotoSql} AS needsShopPhoto
            FROM provider.claims claim
            JOIN provider.businesses business ON business.id = claim.business_id
            WHERE claim.id = @claimId AND claim.claimant_user_id = @caller;

            SELECT history.to_status AS status, history.occurred_at AS at
            FROM provider.claim_status_history history
            JOIN provider.claims claim ON claim.id = history.claim_id
            WHERE history.claim_id = @claimId AND claim.claimant_user_id = @caller
            ORDER BY history.occurred_at, history.id;

            SELECT evidence.id, evidence.evidence_type AS evidenceType, {EvidenceRules.ClaimantStatusSql} AS status,
                   evidence.reference_ciphertext IS NOT NULL AS hasReference, evidence.created_at AS createdAt,
                   evidence.purge_reason AS deletedReason
            FROM provider.claim_evidence evidence
            JOIN provider.claims claim ON claim.id = evidence.claim_id
            WHERE evidence.claim_id = @claimId AND claim.claimant_user_id = @caller
            ORDER BY evidence.created_at, evidence.id;

            {ClaimListingDrafts.OnClaimPageSql};
            """, new
        {
            claimId, caller, appealWindowDays = review.AppealWindowDays, infoRequestDays = review.InfoRequestDays,
            draftDays = review.DraftDays, openStatuses = ClaimStatuses.Open.ToArray(),
            upheldReasons = ClaimMessages.UpheldReasons()
        }, transaction, cancellationToken: ct));
        var claim = await reader.ReadSingleOrDefaultAsync<ClaimRow>();
        var history = (await reader.ReadAsync<HistoryRow>())
            .Select(row => new ClaimHistoryDto(row.Status, Utc(row.At))).ToList();
        var evidence = (await reader.ReadAsync<EvidenceRow>())
            .Select(row => new ClaimEvidenceDto(row.Id, row.EvidenceType, row.Status, row.HasReference,
                Utc(row.CreatedAt), row.DeletedReason)).ToList();
        var listingDraft = await reader.ReadSingleOrDefaultAsync<ClaimListingDrafts.OnClaimPage>();
        if (claim is null) return null;

        return new ClaimDto(claim.Id, claim.Status, claim.ClaimType, claim.Relationship,
            new ClaimTargetDto(claim.BusinessId, claim.BusinessName), EvidenceRules.RequiredFor(claim.NeedsShopPhoto),
            evidence,
            claim.DecisionReasonCode, claim.DecisionNote, claim.InfoRequested, claim.Appealable,
            UtcOrNull(claim.SubmitBy), UtcOrNull(claim.RespondBy), UtcOrNull(claim.AppealBy),
            claim.AppealClosedReason, history, Utc(claim.CreatedAt), listingDraft?.ToDto());
    }

    private sealed record ClaimableBusiness(Guid Id, string Name, string VerificationStatus, string ManagementStatus,
        bool IsOwnDraft);

    private sealed record ClaimRow(Guid Id, string Status, string ClaimType, string Relationship, Guid BusinessId,
        string BusinessName, string? DecisionReasonCode, DateTime CreatedAt, string? DecisionNote,
        string? InfoRequested, bool Appealable, DateTime? AppealBy, string? AppealClosedReason, DateTime? SubmitBy,
        DateTime? RespondBy, bool NeedsShopPhoto);

    private sealed record SummaryRow(Guid Id, string Status, string ClaimType, Guid BusinessId, string BusinessName,
        DateTime CreatedAt, bool Appealable, bool HasMessage);

    private sealed record HistoryRow(string Status, DateTime At);

    private sealed record EvidenceRow(Guid Id, string EvidenceType, string Status, bool HasReference,
        DateTime CreatedAt, string? DeletedReason);

    // Npgsql reads timestamptz as a UTC DateTime.
    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? UtcOrNull(DateTime? value) => value is { } time ? Utc(time) : null;

    private sealed record ClaimantScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller);

    private sealed record ClaimMove(Guid ClaimId, string? From, string To);

    private sealed record MovingClaim(string Status, Guid BusinessId);
}

/// <summary>
/// Transaction-scoped advisory locks of the Provider module (design §5, architect review). The two-key form keeps
/// each lock's key space apart; the first key names the lock. Order, where one path takes several: the claimant,
/// then the business, then rows. Released at commit or rollback, so none can stay held.
/// </summary>
public static class ProviderLocks
{
    /// <summary>The claims of one claimant: serialises the count of open claims.</summary>
    public const int ClaimantClaims = 50_001;

    /// <summary>The open claims on one business: serialises conflict grouping (PROV-03.3).</summary>
    public const int BusinessClaims = 50_002;

    /// <summary>One staff member's evidence views: serialises the hourly count (security ST-052 S-3).</summary>
    public const int StaffEvidenceViews = 50_003;

    /// <summary>The session lock of a <c>starter-listings</c> command: one at a time (ST-083 design §9.2).</summary>
    public const int StarterListings = 50_004;

    /// <summary>
    /// The first lock of every path that needs it (design ST-050 §5). A path that already holds a claim or an evidence
    /// row must never ask for it: one that has this lock may be waiting for that row, and the two would deadlock
    /// (CS-45).
    /// </summary>
    public static Task LockClaimantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid claimant,
        CancellationToken ct) => LockAsync(connection, transaction, ClaimantClaims, claimant, ct);

    /// <summary>
    /// The claimant lock if it is free now, else false without waiting: for the retention job, which holds rows and
    /// must never wait on a claimant (BUG-022). The same two keys as <see cref="LockClaimantAsync"/>, so it excludes
    /// exactly the claimant's paths.
    /// </summary>
    public static Task<bool> TryLockClaimantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid claimant, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT pg_try_advisory_xact_lock(@lockKind, hashtext(@id::text))",
            new { lockKind = ClaimantClaims, id = claimant }, transaction, cancellationToken: ct));

    public static Task LockBusinessAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid business,
        CancellationToken ct) => LockAsync(connection, transaction, BusinessClaims, business, ct);

    public static Task LockStaffEvidenceViewsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid staffUserId, CancellationToken ct) =>
        LockAsync(connection, transaction, StaffEvidenceViews, staffUserId, ct);

    private static Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int lockKind, Guid id,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(@lockKind, hashtext(@id::text))",
            new { lockKind, id }, transaction, cancellationToken: ct));
}
