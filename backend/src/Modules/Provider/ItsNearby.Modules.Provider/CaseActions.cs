using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-90.4a's body (design §26.1). The note is internal: the claimant never reads it (S-5).</summary>
public sealed record EscalateCaseRequest(string? ReasonCode, string? Note);

/// <summary>API-90.4b's body (design §26.2): the listing the claim moves to, and an internal note.</summary>
public sealed record LinkClaimRequest(Guid? BusinessId, string? Note);

/// <summary>The rules shared by escalate and link (AD-03, DEC-045, design §26–§29).</summary>
public static class CaseActions
{
    /// <summary>Escalation reasons; migration 0049's <c>ck_vcase_escalation_reason</c> holds the same list.</summary>
    public static readonly IReadOnlySet<string> EscalationReasons = new HashSet<string>(
        ["SUSPECTED_FRAUD", "EVIDENCE_UNCLEAR", "POLICY_QUESTION", "OTHER"], StringComparer.Ordinal);

    /// <summary>The history reason of a claim moved to the listing it duplicates.</summary>
    public const string LinkedToExisting = "LINKED_TO_EXISTING";

    public static Error? ProblemOf(EscalateCaseRequest request)
    {
        if (request.ReasonCode is not { } reason || !EscalationReasons.Contains(reason))
            return ProviderErrors.Validation(
                $"reasonCode must be one of {string.Join(", ", EscalationReasons.Order())}.");
        return NoteProblem(request.Note);
    }

    public static Error? ProblemOf(LinkClaimRequest request) =>
        request.BusinessId is null ? ProviderErrors.Validation("businessId is required.") : NoteProblem(request.Note);

    /// <summary>OPS-01.3: an admin action says why, as a decision's note does.</summary>
    private static Error? NoteProblem(string? note)
    {
        var length = note?.Trim().Length ?? 0;
        if (length < Decisions.MinimumNoteLength)
            return ProviderErrors.Validation(
                $"note must say why, in at least {Decisions.MinimumNoteLength} characters.");
        return length > Decisions.MaximumNoteLength
            ? ProviderErrors.Validation($"note must be at most {Decisions.MaximumNoteLength} characters.")
            : null;
    }

    /// <summary>The internal note, kept with the case's other staff notes (append-only, S-5).</summary>
    internal static Task WriteNoteAsync(CaseActionScope scope, Guid caseId, string note, DateTime now,
        CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.verification_case_notes (id, case_id, author_user_id, note, created_at)
            VALUES (@id, @caseId, @caller, @note, @now)
            """, new { id = scope.Dependencies.Ids.NewId(), caseId, caller = scope.Caller, note = note.Trim(), now },
            scope.Transaction, cancellationToken: ct));

    /// <summary>OPS-01.1: the action, its reason and the note (masked by the writer) in the same transaction.</summary>
    internal static Task AuditAsync(CaseActionScope scope, (string Action, Guid ClaimId, Guid BusinessId) target,
        (string? ReasonCode, string Note, object Diff) detail, CancellationToken ct) =>
        scope.Dependencies.Audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(target.Action,
            AuditCategories.Ownership, AuditTargets.Claim, target.ClaimId,
            scope.Dependencies.Actors.CurrentUser(scope.Caller), scope.Dependencies.Actors.CurrentCorrelationId())
        {
            BusinessId = target.BusinessId, ReasonCode = detail.ReasonCode, ReasonText = detail.Note.Trim(),
            Diff = detail.Diff
        }, ct);

    /// <summary>
    /// Design §2, as a decision applies it: not someone who is part of the case, only its assignee, and only on the
    /// version the caller read. The case is unlocked when this runs only if the caller holds its business lock.
    /// </summary>
    internal static async Task<Error?> CallerProblemAsync(CaseActionScope scope, ActionCase locked,
        int claimVersion, CancellationToken ct)
    {
        if (await CaseParticipants.IsPartOfCaseAsync(scope.Connection, scope.Transaction, scope.Dependencies.Staff,
                (scope.Caller, new CaseSides(locked.ClaimantId, locked.ConflictGroupId, locked.BusinessId)), ct))
            return VerificationErrors.ConflictOfInterest;
        if (locked.AssignedTo is { } assignee && assignee != scope.Caller) return DecisionErrors.CaseAssignedToOther;
        return locked.ClaimVersion == claimVersion ? null : DecisionErrors.VersionConflict;
    }

    /// <summary>
    /// The claim and its case, locked in the §8 order (claim row, then case row). The caller found the case first;
    /// cases are never deleted, so both rows exist.
    /// </summary>
    internal static async Task<ActionCase> LockRowsAsync(CaseActionScope scope, Guid caseId, CancellationToken ct)
    {
        var claim = await scope.Connection.QuerySingleAsync<ActionClaimRow>(new CommandDefinition("""
            SELECT claim.id, claim.status, claim.claim_type AS claimType, claim.claimant_user_id AS claimantId,
                   claim.business_id AS businessId, claim.conflict_group_id AS conflictGroupId, claim.version
            FROM provider.claims claim
            WHERE claim.id = (SELECT claim_id FROM provider.verification_cases WHERE id = @caseId)
            FOR UPDATE
            """, new { caseId }, scope.Transaction, cancellationToken: ct));
        var review = await scope.Connection.QuerySingleAsync<ActionCaseRow>(new CommandDefinition("""
            SELECT id, queue, status, assigned_to AS assignedTo
            FROM provider.verification_cases WHERE id = @caseId
            FOR UPDATE
            """, new { caseId }, scope.Transaction, cancellationToken: ct));
        return new ActionCase(review.Id, review.Queue, review.Status, review.AssignedTo, claim.Id, claim.Status,
            claim.ClaimType, claim.ClaimantId, claim.BusinessId, claim.ConflictGroupId, claim.Version);
    }

    /// <summary>A case anyone may still act on, as a decision requires (SM-02).</summary>
    internal static bool IsOpen(ActionCase locked) => IsOpen(locked.CaseStatus);

    private static bool IsOpen(string caseStatus) => caseStatus is CaseStatuses.Open or CaseStatuses.Assigned;

    /// <summary>
    /// Design §28: an open case on the claimant's own new business, in a queue a link may move. The case view and
    /// the link both ask this, so the form shows only where the link would be accepted.
    /// </summary>
    internal static bool IsLinkable(string claimType, bool isClaimantsDraft, string caseStatus, string queue) =>
        claimType == ClaimTypes.NewBusinessVerification && isClaimantsDraft && IsOpen(caseStatus)
        && queue is (CaseQueues.Standard or CaseQueues.HighRisk);

    private sealed record ActionClaimRow(Guid Id, string Status, string ClaimType, Guid ClaimantId, Guid BusinessId,
        Guid? ConflictGroupId, int Version);

    private sealed record ActionCaseRow(Guid Id, string Queue, string Status, Guid? AssignedTo);
}

/// <summary>Escalate's and link's own errors (design §28).</summary>
/// <summary>
/// S-2, S-12: a phone OTP proves the number it was sent to. That was the draft's, so once a claim is linked it proves
/// nothing about the listing. ST-051 changes this one rule, to count a number that is one of the listing's phones.
/// </summary>
internal static class PhoneOtpProof
{
    public const string EvidenceType = "BUSINESS_PHONE_OTP";

    public static bool Counts(string evidenceType, bool isLinked) => evidenceType == EvidenceType && !isLinked;
}

public static class CaseActionErrors
{
    public static readonly Error CaseNotEscalatable = new("case_not_escalatable",
        "Only an open case in the standard queue can be escalated.", StatusCodes.Status422UnprocessableEntity);

    public static readonly Error CaseNotLinkable = new("case_not_linkable",
        "Only an open case on a claimant's own new business can be linked to an existing listing.",
        StatusCodes.Status422UnprocessableEntity);

    public static readonly Error NotALinkCandidate = new("not_a_link_candidate",
        "That listing isn't a match for this business. Pick one of the listed matches.",
        StatusCodes.Status422UnprocessableEntity);

    public static readonly Error LinkTargetNotClaimable = new("link_target_not_claimable",
        "The claimant already has an open claim on that listing.", StatusCodes.Status422UnprocessableEntity);
}

/// <summary>One action's connection, transaction, caller and services.</summary>
internal sealed record CaseActionScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
    DecisionDependencies Dependencies);

/// <summary>The locked claim and case an action works on.</summary>
internal sealed record ActionCase(Guid CaseId, string Queue, string CaseStatus, Guid? AssignedTo, Guid ClaimId,
    string ClaimStatus, string ClaimType, Guid ClaimantId, Guid BusinessId, Guid? ConflictGroupId, int ClaimVersion);
