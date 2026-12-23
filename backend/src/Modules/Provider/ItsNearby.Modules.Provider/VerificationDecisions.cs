using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-90.4's body (design §6). <see cref="Note"/> is shown to the claimant; the internal note is not (S-5).
/// </summary>
public sealed record DecisionRequest(string? Decision, string? ReasonCode, string? Note, string? InternalNote,
    IReadOnlyList<EvidenceDecision>? EvidenceDecisions);

public sealed record EvidenceDecision(Guid EvidenceId, string? Status);

/// <summary>The decisions of API-90.4 and their reason codes (PROV-03.1, UX-AD-03, OPS-01.3).</summary>
public static class Decisions
{
    public const string Approve = "APPROVE";
    public const string Reject = "REJECT";
    public const string RequestInfo = "REQUEST_INFO";
    public const string Uphold = "UPHOLD";
    public const string Deny = "DENY";

    /// <summary>The reason an approval rejects every other open claim of its conflict group (SM-02).</summary>
    public const string ConflictResolved = "CONFLICT_RESOLVED";

    public const int MinimumNoteLength = 10;
    public const int MaximumNoteLength = 1000;
    public const int MaximumInternalNoteLength = 2000;

    /// <summary>Each decision's reason codes; REJECT's are PROV-03.1's.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ReasonCodes =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Approve] = Set("DOCUMENTS_VERIFIED", "PHONE_VERIFIED", "STOREFRONT_VERIFIED"),
            [Reject] = Set("INSUFFICIENT_EVIDENCE", "MISMATCH", "SUSPECTED_FRAUD", "DUPLICATE", "OTHER"),
            [RequestInfo] = Set("MORE_EVIDENCE_NEEDED", "UNREADABLE_DOCUMENT", "NAME_MISMATCH"),
            [Uphold] = Set("NEW_EVIDENCE", "DECISION_ERROR"),
            [Deny] = Set("NO_NEW_EVIDENCE", "DECISION_CONFIRMED")
        };

    /// <summary>A claimant must read why (OPS-01.3): the note is required for these.</summary>
    public static readonly IReadOnlySet<string> NeedNote = Set(Reject, RequestInfo, Deny);

    /// <summary>Decisions on an appeal (PROV-03.2); the others decide a claim in review.</summary>
    public static readonly IReadOnlySet<string> OnAppeal = Set(Uphold, Deny);

    public static readonly IReadOnlySet<string> EvidenceStatuses = Set("ACCEPTED", "INSUFFICIENT", "REJECTED");

    /// <summary>The request's first problem, or null.</summary>
    public static Error? ProblemOf(DecisionRequest request)
    {
        if (request.Decision is not { } decision || !ReasonCodes.TryGetValue(decision, out var reasons))
            return Invalid($"decision must be one of {string.Join(", ", ReasonCodes.Keys)}.");
        if (request.ReasonCode is not { } reason || !reasons.Contains(reason))
            return Invalid($"reasonCode must be one of {string.Join(", ", reasons.Order())} for {decision}.");
        var noteLength = request.Note?.Trim().Length ?? 0;
        if (NeedNote.Contains(decision) && noteLength < MinimumNoteLength)
            return Invalid($"note must say why, in at least {MinimumNoteLength} characters.");
        if (noteLength > MaximumNoteLength) return Invalid($"note must be at most {MaximumNoteLength} characters.");
        if (request.InternalNote?.Trim().Length > MaximumInternalNoteLength)
            return Invalid($"internalNote must be at most {MaximumInternalNoteLength} characters.");
        if (request.EvidenceDecisions?.Any(item => item.Status is null || !EvidenceStatuses.Contains(item.Status))
            is true)
            return Invalid($"each evidence status must be one of {string.Join(", ", EvidenceStatuses.Order())}.");
        return null;
    }

    private static Error Invalid(string message) => ProviderErrors.Validation(message);

    private static IReadOnlySet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);
}

/// <summary>The decision's own errors (design §2).</summary>
public static class DecisionErrors
{
    public const string CaseAssignedToOtherCode = "case_assigned_to_other";

    public static readonly Error CaseAssignedToOther = new(CaseAssignedToOtherCode,
        "Another staff member has this case. Ask them, or have it reassigned.", StatusCodes.Status409Conflict);

    /// <summary>API-90.4: CONFLICT, HIGH_RISK and APPEAL cases are decided by a platform admin.</summary>
    public static readonly Error AdminOnly = new(ErrorCodes.Forbidden,
        "Only a platform admin can decide a case in this queue.", StatusCodes.Status403Forbidden);

    /// <summary>PROV-03.2: an appeal goes to someone other than who rejected the claim.</summary>
    public static readonly Error SameReviewer = new(VerificationErrors.ConflictOfInterestCode,
        "You made the decision under appeal, so another staff member must review it.",
        StatusCodes.Status403Forbidden);

    /// <summary>Security ST-052 S-11: who moved a claim to an existing listing doesn't decide it.</summary>
    public static readonly Error SameLinker = new(VerificationErrors.ConflictOfInterestCode,
        "You linked this claim to its listing, so another staff member must decide it.",
        StatusCodes.Status403Forbidden);

    /// <summary>ST-081 design §6: a locked or closed account would get no role from the approval.</summary>
    public static readonly Error ClaimantNotActive = new("claimant_not_active",
        "The claimant's account is locked or closed, so the claim can't be approved. Reject it, or unlock the account.",
        StatusCodes.Status409Conflict);

    public static readonly Error VersionConflict = new(ErrorCodes.VersionConflict,
        "The claim changed since you opened it. Reload the case and decide again.",
        StatusCodes.Status412PreconditionFailed);

    public static readonly Error UnknownEvidence = ProviderErrors.Validation(
        "evidenceDecisions may only name evidence on this claim.");
}
