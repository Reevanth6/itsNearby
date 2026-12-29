using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The writes of one decision (design §6), on rows <see cref="VerificationDecider"/> already holds: the claim and its
/// history, the case, evidence, the internal note, an appeal, and on approval the business and its group.
/// </summary>
internal sealed class DecisionWrites(DecisionScope scope, LockedDecision locked, DecisionDependencies dependencies)
{
    private const string ClaimAggregate = "Claim";
    private const string BusinessAggregate = "Business";

    private string Decision => scope.Request.Decision!;
    private string ReasonCode => scope.Request.ReasonCode!;
    private Guid Caller => scope.Caller.UserId;

    /// <summary>The note the claimant reads, or null when none was written.</summary>
    private string? ClaimantNote => scope.Request.Note?.Trim() is { Length: > 0 } note ? note : null;

    /// <returns>A problem the rows show only now (an evidence id of another claim), or null.</returns>
    public async Task<Error?> ApplyAsync(CancellationToken ct)
    {
        if (!await UpdateEvidenceAsync(ct)) return DecisionErrors.UnknownEvidence;
        var now = dependencies.Clock.UtcNow.UtcDateTime;
        var claimStatus = Decision switch
        {
            Decisions.Approve => ClaimStatuses.Approved,
            Decisions.RequestInfo => ClaimStatuses.InfoRequested,
            Decisions.Uphold => ClaimStatuses.InReview,
            _ => ClaimStatuses.Rejected
        };
        var caseStatus = Decision switch
        {
            Decisions.RequestInfo => CaseStatuses.WaitingOnClaimant,
            Decisions.Uphold => CaseStatuses.Assigned,
            _ => CaseStatuses.Decided
        };
        await MoveClaimAsync(locked.Claim, claimStatus, ReasonCode, ClaimantNote, now, ct);
        await MoveCaseAsync(locked.Case.Id, caseStatus, now, ct);
        if (Decisions.OnAppeal.Contains(Decision)) await DecideAppealAsync(now, ct);
        if (Decision == Decisions.Approve) await ApproveAsync(now, ct);
        await WriteInternalNoteAsync(now, ct);
        // Every decision tells the claimant, an upheld appeal too (back IN_REVIEW; PROV-03.2, EVT-07).
        await AnnounceAsync(locked.Claim, claimStatus, ReasonCode, ct);
        await AuditAsync(locked.Claim, claimStatus, ReasonCode, ct);
        return null;
    }

    private async Task<bool> UpdateEvidenceAsync(CancellationToken ct)
    {
        var items = scope.Request.EvidenceDecisions ?? [];
        if (items.Count == 0) return true;
        var updated = await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claim_evidence evidence SET status = item.status
            FROM unnest(@ids, @statuses) AS item(id, status)
            WHERE evidence.id = item.id AND evidence.claim_id = @claimId
            """, new
        {
            ids = items.Select(item => item.EvidenceId).ToArray(),
            statuses = items.Select(item => item.Status!).ToArray(), claimId = locked.Claim.Id
        }, scope.Transaction, cancellationToken: ct));
        return updated == items.Select(item => item.EvidenceId).Distinct().Count();
    }

    /// <summary>
    /// decided_by names who made a final decision only: an appeal is then reviewed by someone else (OPS-01.4), and a
    /// request for information or an upheld appeal doesn't change who that was.
    /// </summary>
    private Task MoveClaimAsync(LockedClaimRow claim, string status, string reasonCode, string? note, DateTime now,
        CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims
            SET status = @status, decision_reason_code = @reasonCode, decision_note = @note,
                decided_by = CASE WHEN @isFinal THEN @Caller ELSE decided_by END,
                decided_at = CASE WHEN @isFinal THEN @now ELSE decided_at END
            WHERE id = @Id;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id, reason_code)
            VALUES (@historyId, @Id, @from, @status, @Caller, @reasonCode);
            """, new
        {
            status, reasonCode, note, Caller, now, claim.Id,
            isFinal = status is ClaimStatuses.Approved or ClaimStatuses.Rejected,
            historyId = dependencies.Ids.NewId(), from = claim.Status
        }, scope.Transaction, cancellationToken: ct));

    private Task MoveCaseAsync(Guid caseId, string status, DateTime now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.verification_cases
            SET status = @status, updated_at = @now, version = version + 1,
                assigned_to = CASE WHEN @status = 'CLOSED' THEN assigned_to ELSE coalesce(assigned_to, @Caller) END,
                assigned_at = coalesce(assigned_at, @now),
                decided_at = CASE WHEN @status IN ('DECIDED', 'CLOSED') THEN @now ELSE decided_at END
            WHERE id = @caseId
            """, new { status, now, Caller, caseId }, scope.Transaction, cancellationToken: ct));

    private Task DecideAppealAsync(DateTime now, CancellationToken ct) =>
        CloseAppealAsync(locked.Claim.Id, Decision == Decisions.Uphold ? "UPHELD" : "DENIED", ClaimantNote, now, ct);

    /// <summary>PROV-03.2: an appeal ends with its claim; a rival of an approved claim has its appeal denied.</summary>
    private Task CloseAppealAsync(Guid claimId, string status, string? note, DateTime now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claim_appeals
            SET status = @status, decided_by = @Caller, decided_at = @now, decision_note = @note
            WHERE claim_id = @claimId AND status = 'OPEN'
            """, new { status, Caller, now, note, claimId }, scope.Transaction, cancellationToken: ct));

    /// <summary>SM-02/SM-03: the business is VERIFIED and MANAGED; the group's other claims are rejected.</summary>
    private async Task ApproveAsync(DateTime now, CancellationToken ct)
    {
        var business = locked.Business;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses
            SET verification_status = 'VERIFIED', verified_at = @now, management_status = 'MANAGED',
                -- S-9: the last owner's confirmations end with a reclaim. Not on a first approval, whose creator's
                -- own confirmations count (BUG-032 design §5).
                management_changed_at = CASE WHEN @isReclaim THEN @now ELSE management_changed_at END,
                -- ST-121: nor does a link that somebody asked for before the reclaim wait for staff again.
                website_url = CASE WHEN @isReclaim THEN approved_website_url ELSE website_url END,
                website_asked_at = CASE WHEN @isReclaim THEN NULL ELSE website_asked_at END,
                website_asked_by = CASE WHEN @isReclaim THEN NULL ELSE website_asked_by END
            WHERE id = @Id;
            UPDATE provider.branches SET data_stale_since = NULL WHERE business_id = @Id AND @isReclaim;
            INSERT INTO provider.business_status_history
              (id, business_id, dimension, from_status, to_status, reason_code, evidence_ref, actor_user_id,
               occurred_at)
            SELECT moved.id, @Id, moved.dimension, moved.from_status, moved.to_status, 'CLAIM_APPROVED', @claimId,
                   @Caller, @now
            FROM (VALUES (@verificationId, 'VERIFICATION', @VerificationStatus, 'VERIFIED'),
                         (@managementId, 'MANAGEMENT', @ManagementStatus, 'MANAGED'))
                 AS moved(id, dimension, from_status, to_status)
            WHERE moved.from_status IS DISTINCT FROM moved.to_status;
            """, new
        {
            now, business.Id, business.VerificationStatus, business.ManagementStatus, Caller,
            isReclaim = business.ManagementStatus == ManagementStatuses.Unmanaged,
            verificationId = dependencies.Ids.NewId(), managementId = dependencies.Ids.NewId(),
            claimId = locked.Claim.Id
        }, scope.Transaction, cancellationToken: ct));
        foreach (var loser in locked.Claims.Where(claim => claim.Id != locked.Claim.Id))
        {
            await MoveClaimAsync(loser, ClaimStatuses.Rejected, Decisions.ConflictResolved, null, now, ct);
            foreach (var review in locked.Cases.Where(review => review.ClaimId == loser.Id))
                await MoveCaseAsync(review.Id, CaseStatuses.Closed, now, ct);
            if (loser.Status == ClaimStatuses.Appealed) await CloseAppealAsync(loser.Id, "DENIED", null, now, ct);
            await AnnounceAsync(loser, ClaimStatuses.Rejected, Decisions.ConflictResolved, ct);
            await AuditAsync(loser, ClaimStatuses.Rejected, Decisions.ConflictResolved, ct);
        }
        await dependencies.Outbox.WriteAsync(scope.Connection, scope.Transaction, ProviderEvents.ProviderVerified,
            BusinessAggregate, business.Id,
            new ProviderVerifiedPayload(business.Id, locked.Claim.Id, locked.Claim.ClaimantId, Caller),
            dependencies.Actors.CurrentCorrelationId(), Caller);
    }

    private Task WriteInternalNoteAsync(DateTime now, CancellationToken ct) =>
        scope.Request.InternalNote?.Trim() is not { Length: > 0 } note
            ? Task.CompletedTask
            : scope.Connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO provider.verification_case_notes (id, case_id, author_user_id, note, created_at)
                VALUES (@id, @caseId, @Caller, @note, @now)
                """, new { id = dependencies.Ids.NewId(), caseId = locked.Case.Id, Caller, note, now },
                scope.Transaction, cancellationToken: ct));

    private Task AnnounceAsync(LockedClaimRow claim, string status, string reasonCode, CancellationToken ct) =>
        dependencies.Outbox.WriteAsync(scope.Connection, scope.Transaction, ProviderEvents.ClaimDecided,
            ClaimAggregate, claim.Id,
            new ClaimDecidedPayload(claim.Id, locked.Business.Id, claim.ClaimantId, status, reasonCode),
            dependencies.Actors.CurrentCorrelationId(), Caller);

    private Task AuditAsync(LockedClaimRow claim, string status, string reasonCode, CancellationToken ct)
    {
        var action = claim.Status == ClaimStatuses.Appealed
            ? AuditActions.ClaimAppealDecided
            : AuditActions.ClaimDecided;
        return dependencies.Audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(action,
            AuditCategories.Ownership, AuditTargets.Claim, claim.Id, dependencies.Actors.CurrentUser(Caller),
            dependencies.Actors.CurrentCorrelationId())
        {
            BusinessId = locked.Business.Id,
            Diff = new { caseId = locked.Case.Id, from = claim.Status, to = status, reasonCode }
        }, ct);
    }
}
