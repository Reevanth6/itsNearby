using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A staff decision on a waiting rename (ST-053 design §21.3, DEC-055): <c>APPROVE</c> or <c>REJECT</c>, the staff
/// member's reason code, a note for the audit log, which the owner never sees, and <see cref="RequestedAt"/>, the
/// request time staff read: the decision's fencing token.
/// </summary>
public sealed record RenameDecisionRequest(string? Decision, string? ReasonCode, string? Note,
    DateTimeOffset? RequestedAt);

/// <summary>A decision's answer: the business and its new version.</summary>
public sealed record RenameDecisionDto(Guid BusinessId, int Version);

/// <summary>A business's names as a pair: the English one and the optional Kannada one.</summary>
public sealed record RenameNamesDto(string DisplayName, string? DisplayNameKn);

/// <summary>DEC-056: the names a business had before its last approved rename, and when they were replaced.</summary>
public sealed record PreviousNamesDto(string DisplayName, string? DisplayNameKn, DateTimeOffset ReplacedAt);

/// <summary>
/// API (design §21.3, §22.2, §24): a verified business whose rename waits for staff. Public facts only: the names
/// customers see now, the waiting ones, the categories and the localities of its published shops (no service-area
/// branch's, LOC-05). Never who asked, a phone or the legal name (security S-12). <see cref="Previous"/> is staff-only
/// (DEC-056).
/// </summary>
public sealed record RenameReviewItemDto(Guid BusinessId, RenameNamesDto Current, RenameNamesDto Pending,
    DateTimeOffset RequestedAt, string VerificationStatus, int BranchCount, IReadOnlyList<string> Categories,
    IReadOnlyList<string> Localities, PreviousNamesDto? Previous);

/// <summary>The decisions and staff reason codes of design §21.3, and the checks of a request.</summary>
public static class BusinessRenameDecisions
{
    public const string Approve = "APPROVE";
    public const string Reject = BranchReviewDecisions.Reject;

    /// <summary>
    /// Not a request's decision: the event's and the audit's for a rename dropped because the business is no longer
    /// VERIFIED (architect §22.1 A1, b0b review), with <see cref="NotVerifiedReason"/> as its reason code.
    /// </summary>
    public const string Drop = "DROP";
    public const string NotVerifiedReason = "NOT_VERIFIED";

    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Reasons =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Approve] = new HashSet<string>(StringComparer.Ordinal) { "MATCHES_BUSINESS", "MINOR_CHANGE" },
            [Reject] = new HashSet<string>(StringComparer.Ordinal)
            {
                "MISLEADING", "IMPERSONATION", "CONTACT_OR_PROMOTION", BranchReviewDecisions.Other
            }
        };

    /// <summary>
    /// The request's first problem, or null: the decision, reason code and note as slice 5 checks them (a REJECT
    /// explains itself in at least 10 characters, any note is at most 500), then <c>requestedAt</c>, which is
    /// required.
    /// </summary>
    public static Error? ProblemOf(RenameDecisionRequest request) =>
        BranchReviewDecisions.ProblemOf(new BranchReviewDecisionRequest(request.Decision, request.ReasonCode,
            request.Note), Reasons)
        ?? (request.RequestedAt is null
            ? ProviderErrors.Validation("requestedAt must be the request time of the rename you read.")
            : null);
}

/// <summary>The decisions' refusals (design §21.3, §22.3). Each says what staff can do next.</summary>
public static class BusinessRenameErrors
{
    /// <summary>No business, an archived one, or no rename waiting: decided by someone else, or withdrawn.</summary>
    public static readonly Error NotWaiting = new(ErrorCodes.NotFound,
        "This business has no rename waiting: someone decided it, or the owner withdrew it or archived the business.",
        StatusCodes.Status404NotFound);

    /// <summary>01 "Platform staff vs business roles", J10 (security ST-051 S-14).</summary>
    public static readonly Error ConflictOfInterest = new(VerificationErrors.ConflictOfInterestCode,
        "You hold a role on this business, claim it, or asked for this rename, so another staff member must decide.",
        StatusCodes.Status403Forbidden);

    /// <summary>The fencing token: the owner asked again or withdrew since staff read it (design §21.3).</summary>
    public static readonly Error Changed = new(ErrorCodes.Conflict,
        "The owner changed or withdrew this rename. Open it again to see the name waiting now.",
        StatusCodes.Status409Conflict);

    /// <summary>Design §24: a code of its own, so the console tells a dropped rename from a changed one.</summary>
    public const string DroppedCode = "rename_dropped";

    /// <summary>Architect §22.1 A1: only a VERIFIED business's rename is decided; any other is dropped.</summary>
    public static readonly Error NotVerified = new(DroppedCode,
        "This business is no longer verified, so its rename was dropped. Nothing else changed.",
        StatusCodes.Status409Conflict);
}
