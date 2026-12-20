using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.22 request: the claimant's answer, and the evidence on the claim it points to.</summary>
public sealed record RespondToClaimRequest(string? Note, IReadOnlyList<Guid>? EvidenceIds);

/// <summary>API-40.23 request.</summary>
public sealed record AppealClaimRequest(string? Reason);

/// <summary>Appeal rules shared by the claim read and the appeal itself (PROV-03.2).</summary>
public static class ClaimAppeals
{
    public const int MinimumReasonLength = 20;
    public const int MaximumReasonLength = 2000;

    // The three parts of the rule, read alone by AppealClosedSql. Each reads the alias claim.
    private const string WithinWindowSql =
        "claim.decided_at > now() - make_interval(days => @appealWindowDays)";

    private const string AppealUsedSql = """
        EXISTS (SELECT 1 FROM provider.claim_appeals appeal
                WHERE appeal.claim_id = claim.id
                  AND (appeal.created_at >= claim.decided_at OR appeal.status = 'DENIED'))
        """;

    private const string BusinessVerifiedSql = """
        EXISTS (SELECT 1 FROM provider.businesses claimed
                WHERE claimed.id = claim.business_id AND claimed.verification_status = 'VERIFIED')
        """;

    /// <summary>
    /// A REJECTED claim may be appealed once per rejection, within the window after its decision, while its business
    /// is not verified: once another claim has won, taking it over is an ownership transfer (D038), as for a new
    /// claim. Reads the alias <c>claim</c> and the parameter <c>@appealWindowDays</c>; the window uses the database
    /// clock. The decision refuses an approval on a verified business too, for an appeal that raced the approval. A
    /// denial leaves the claim REJECTED with a new decision time, but it ends that rejection's one appeal, so a denied
    /// appeal closes appeals for good (BUG-019).
    /// </summary>
    public const string IsAppealableSql = $"""
        (claim.status = 'REJECTED' AND {WithinWindowSql} AND NOT {AppealUsedSql} AND NOT {BusinessVerifiedSql})
        """;

    /// <summary>
    /// Why a REJECTED claim can't be appealed (ST-053 §28.4, UX U30), else null: the client can't work it out from
    /// <c>appealable</c>. An appeal already made says most, then a verified business, then the window.
    /// </summary>
    public const string AppealClosedSql = $"""
        CASE WHEN claim.status <> 'REJECTED' OR {IsAppealableSql} THEN NULL
             WHEN {AppealUsedSql} THEN 'APPEALED'
             WHEN {BusinessVerifiedSql} THEN 'BUSINESS_VERIFIED'
             ELSE 'WINDOW_PASSED' END
        """;

    /// <summary>The last day to appeal an appealable claim (UX U36), on the database clock as the rule is.</summary>
    public const string AppealBySql = $"""
        CASE WHEN {IsAppealableSql} THEN claim.decided_at + make_interval(days => @appealWindowDays) END
        """;
}

/// <summary>
/// ST-050 slice 3a: what a claimant does after a moderator's decision. Responding to an information request moves the
/// claim back to IN_REVIEW and its case off WAITING_ON_CLAIMANT (API-40.22); an appeal reopens a rejected claim in
/// the APPEAL queue (API-40.23, PROV-03.2, AC-PROV-03). The listing is untouched either way (INV-04).
/// </summary>
public sealed class ClaimFollowUpService(IDbConnectionFactory database, ClaimEvidenceDependencies dependencies)
{
    private const int MaximumNoteLength = 1000;

    public async Task<Result<ClaimDto>> RespondAsync(Guid caller, Guid claimId, RespondToClaimRequest request,
        CancellationToken ct)
    {
        var note = request.Note?.Trim() ?? "";
        var evidenceIds = (request.EvidenceIds ?? []).Distinct().ToArray();
        if (note.Length is 0 or > MaximumNoteLength)
            return Result<ClaimDto>.Fail(
                ProviderErrors.Validation($"note must be 1 to {MaximumNoteLength} characters."));
        if (evidenceIds.Length > EvidenceRules.MaximumPerClaim)
            return Result<ClaimDto>.Fail(ProviderErrors.Validation(
                $"evidenceIds names at most {EvidenceRules.MaximumPerClaim} items."));

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var claim = await LockClaimAsync(connection, transaction, caller, claimId, ct);
        if (claim is null) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        var status = claim.Status;
        if (!ClaimStateMachine.CanMove(status, ClaimStatuses.InReview, ClaimActor.Claimant))
            return Result<ClaimDto>.Fail(ProviderErrors.InvalidTransition);
        var onClaim = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM provider.claim_evidence WHERE claim_id = @claimId AND id = ANY(@evidenceIds)",
            new { claimId, evidenceIds }, transaction, cancellationToken: ct));
        if (onClaim != evidenceIds.Length)
            return Result<ClaimDto>.Fail(ProviderErrors.Validation("evidenceIds must be evidence on this claim."));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claim_responses (id, claim_id, responder_user_id, note, evidence_ids)
            VALUES (@responseId, @claimId, @caller, @note, @evidenceIds);
            UPDATE provider.verification_cases SET status = 'OPEN', updated_at = now(), version = version + 1
            WHERE claim_id = @claimId AND status = 'WAITING_ON_CLAIMANT';
            """, new { responseId = dependencies.Ids.NewId(), claimId, caller, note, evidenceIds }, transaction,
            cancellationToken: ct));
        await MoveAsync(new ClaimMoveScope(connection, transaction, caller, claimId, claim.BusinessId), status,
            ClaimStatuses.InReview, ct);
        await transaction.CommitAsync(ct);
        return await ReadAsync(connection, caller, claimId, ct);
    }

    public async Task<Result<ClaimDto>> AppealAsync(Guid caller, Guid claimId, AppealClaimRequest request,
        CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is < ClaimAppeals.MinimumReasonLength or > ClaimAppeals.MaximumReasonLength)
            return Result<ClaimDto>.Fail(ProviderErrors.Validation(
                $"reason must be {ClaimAppeals.MinimumReasonLength} to "
                + $"{ClaimAppeals.MaximumReasonLength} characters."));

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // An appeal reopens the claim, so it counts toward the open-claim limits like a new claim (PROV-01.3).
        await ProviderLocks.LockClaimantAsync(connection, transaction, caller, ct);
        var claim = await connection.QuerySingleOrDefaultAsync<AppealedClaim>(new CommandDefinition($"""
            SELECT claim.status, claim.business_id AS businessId, {ClaimAppeals.IsAppealableSql} AS isAppealable
            FROM provider.claims claim
            WHERE claim.id = @claimId AND claim.claimant_user_id = @caller
            FOR UPDATE
            """, new { claimId, caller, appealWindowDays = dependencies.Review.AppealWindowDays }, transaction,
            cancellationToken: ct));
        if (claim is null) return Result<ClaimDto>.Fail(ProviderErrors.NotFound);
        if (!ClaimStateMachine.CanMove(claim.Status, ClaimStatuses.Appealed, ClaimActor.Claimant))
            return Result<ClaimDto>.Fail(ProviderErrors.InvalidTransition);
        if (!claim.IsAppealable) return Result<ClaimDto>.Fail(ProviderErrors.AppealNotAllowed);
        if (await ClaimService.OpenClaimProblemAsync(connection, transaction, caller, claim.BusinessId, ct) is { } open)
            return Result<ClaimDto>.Fail(open);

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claim_appeals (id, claim_id, appellant_user_id, reason)
            VALUES (@appealId, @claimId, @caller, @reason);
            UPDATE provider.verification_cases
            SET queue = 'APPEAL', status = 'OPEN', assigned_to = NULL, sla_due_at = @slaDueAt,
                updated_at = now(), version = version + 1
            WHERE claim_id = @claimId;
            """, new
        {
            appealId = dependencies.Ids.NewId(), claimId, caller, reason,
            slaDueAt = ClaimEvidenceService.AddBusinessDays(dependencies.Clock.UtcNow,
                dependencies.Review.DecisionBusinessDays).UtcDateTime
        }, transaction, cancellationToken: ct));
        await MoveAsync(new ClaimMoveScope(connection, transaction, caller, claimId, claim.BusinessId), claim.Status,
            ClaimStatuses.Appealed, ct);
        await transaction.CommitAsync(ct);
        return await ReadAsync(connection, caller, claimId, ct);
    }

    private static Task<LockedClaim?> LockClaimAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid caller, Guid claimId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<LockedClaim?>(new CommandDefinition("""
            SELECT status, business_id AS businessId FROM provider.claims
            WHERE id = @claimId AND claimant_user_id = @caller FOR UPDATE
            """,
            new { claimId, caller }, transaction, cancellationToken: ct));

    /// <summary>The status, its version, its history row and its audit row, in the caller's transaction.</summary>
    private async Task MoveAsync(ClaimMoveScope scope, string from, string to, CancellationToken ct)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims SET status = @to, updated_at = now(), version = version + 1 WHERE id = @claimId;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id)
            VALUES (@historyId, @claimId, @from, @to, @caller);
            """, new { scope.ClaimId, scope.Caller, from, to, historyId = dependencies.Ids.NewId() },
            scope.Transaction, cancellationToken: ct));
        // The claimant's two moves here: an answer puts the claim back in review, an appeal reopens it (SM-02).
        var action = to == ClaimStatuses.Appealed ? AuditActions.ClaimAppealed : AuditActions.ClaimResponded;
        await dependencies.Audit.WriteAsync(scope.Connection, scope.Transaction, scope.Caller,
            new ClaimAuditSubject(action, AuditTargets.Claim, scope.ClaimId, scope.BusinessId)
            {
                Diff = new { from, to }
            }, ct);
    }

    private async Task<Result<ClaimDto>> ReadAsync(NpgsqlConnection connection, Guid caller, Guid claimId,
        CancellationToken ct) =>
        Result<ClaimDto>.Ok((await ClaimService.ReadAsync(connection, caller, claimId, dependencies.Review, ct))!);

    private sealed record ClaimMoveScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
        Guid ClaimId, Guid BusinessId);

    private sealed record LockedClaim(string Status, Guid BusinessId);

    private sealed record AppealedClaim(string Status, Guid BusinessId, bool IsAppealable);
}
