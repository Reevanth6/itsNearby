using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A staff decision on a waiting link (ST-121 design §5, DEC-107): <c>APPROVE</c> or <c>REJECT</c>, a reason code, a
/// note for the audit log, which the owner never sees, and what staff read: the link and the time it was asked for.
/// Both fence the decision, as the same link may have been refused and asked for again meanwhile.
/// </summary>
public sealed record WebsiteDecisionRequest(string? Decision, string? ReasonCode, string? Note, string? Website,
    DateTimeOffset? RequestedAt);

/// <summary>Staff stop showing an approved link: why, a note, and the link they read.</summary>
public sealed record WebsiteRemovalRequest(string? ReasonCode, string? Note, string? Website);

/// <summary>The business and its new version.</summary>
public sealed record WebsiteDecisionDto(Guid BusinessId, int Version);

/// <summary>A link as staff read it, with the host a browser opens (<see cref="WebsiteLink.HostOf"/>).</summary>
public sealed record WebsiteLinkDto(string Url, string? Host)
{
    public static WebsiteLinkDto Of(string link) => new(link, WebsiteLink.HostOf(link));
}

/// <summary>
/// A verified business whose link waits for staff: the link customers get now, the one asked for, and public facts of
/// the business. Never who asked, a phone or the legal name (security ST-053 S-12).
/// </summary>
public sealed record WebsiteReviewItemDto(Guid BusinessId, string DisplayName, string? DisplayNameKn,
    WebsiteLinkDto? Current, WebsiteLinkDto Pending, DateTimeOffset RequestedAt, string VerificationStatus,
    string OperationalStatus, int BranchCount, IReadOnlyList<string> Categories, IReadOnlyList<string> Localities);

/// <summary>The website on the staff's page of a business (design §8 item 4).</summary>
public sealed record StaffWebsiteDto(WebsiteLinkDto? Current, PreviousWebsiteDto? Previous, bool IsWaiting);

/// <summary>The last approved link that customers no longer get, and since when: staff alone see it.</summary>
public sealed record PreviousWebsiteDto(string Url, DateTimeOffset EndedAt);

/// <summary>
/// API-40.4: the owner's link waits for staff. <see cref="Approved"/> is what customers get meanwhile, null for
/// nothing.
/// </summary>
public sealed record WebsiteReviewDto(string? Approved);

/// <summary>The rule of a waiting link, the reason codes, and the checks of a request.</summary>
public static class BusinessWebsites
{
    public const string Approve = BusinessWebsiteOutcomes.Approve;
    public const string Reject = BusinessWebsiteOutcomes.Reject;

    /// <summary>
    /// Whether the link of <c>business</c> waits for staff (design §2): worked out from the row, never stored. The
    /// condition of <c>ix_business_website_review</c> (0086) is the same, or the index isn't used.
    /// </summary>
    public const string WaitsSql = """
        business.website_url IS NOT NULL AND business.website_url IS DISTINCT FROM business.approved_website_url
        AND business.verification_status = 'VERIFIED' AND business.archived_at IS NULL
        """;

    /// <summary>When it was asked for; a link from before 0086 has no time, so its business's stands in.</summary>
    public const string RequestedAtSql = "coalesce(business.website_asked_at, business.created_at)";

    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> Reasons =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Approve] = new HashSet<string>(StringComparer.Ordinal) { "OWN_WEBSITE", "OWN_PAGE_ELSEWHERE" },
            [Reject] = new HashSet<string>(StringComparer.Ordinal)
            {
                "OTHER_BUSINESS", "CHAT_OR_GROUP", "APP_DOWNLOAD", "UNSAFE_OR_ADULT", "DOES_NOT_OPEN",
                BranchReviewDecisions.Other
            }
        };

    /// <summary>The request's first problem, or null: as for a name, then the link and the time read.</summary>
    public static Error? ProblemOf(WebsiteDecisionRequest request) =>
        BranchReviewDecisions.ProblemOf(new BranchReviewDecisionRequest(request.Decision, request.ReasonCode,
            request.Note), Reasons)
        ?? LinkProblem(request.Website)
        ?? (request.RequestedAt is null
            ? ProviderErrors.Validation("requestedAt must be the request time of the link you read.")
            : null);

    /// <summary>A removal has a refusal's reasons, and its note says why.</summary>
    public static Error? ProblemOf(WebsiteRemovalRequest request) =>
        BranchReviewDecisions.ProblemOf(new BranchReviewDecisionRequest(Reject, request.ReasonCode, request.Note),
            Reasons)
        ?? LinkProblem(request.Website);

    private static Error? LinkProblem(string? link) =>
        string.IsNullOrEmpty(link) ? ProviderErrors.Validation("website must be the link you read.") : null;
}

/// <summary>The refusals of design §5. Each says what staff can do next.</summary>
public static class BusinessWebsiteErrors
{
    public const string NotAllowedCode = "website_not_allowed";

    /// <summary>No business, an archived or unverified one, or no link waiting.</summary>
    public static readonly Error NotWaiting = new(ErrorCodes.NotFound,
        "This business has no website waiting: someone decided it, or the owner took it back.",
        StatusCodes.Status404NotFound);

    public static readonly Error NotShown = new(ErrorCodes.NotFound,
        "Customers see no website of this business: someone removed it, or the owner did.",
        StatusCodes.Status404NotFound);

    /// <summary>
    /// 01 "Platform staff vs business roles", J10, by ST-081's wide rule (<see cref="BusinessParties"/>).
    /// </summary>
    public static readonly Error ConflictOfInterest = new(VerificationErrors.ConflictOfInterestCode,
        "You hold or held a role on this business, created it, claimed it or asked for a link that waits, so another "
        + "staff member must decide.", StatusCodes.Status403Forbidden);

    public static readonly Error Changed = new(ErrorCodes.Conflict,
        "The website changed since you read it. Open it again to see the one there is now.",
        StatusCodes.Status409Conflict);

    /// <summary>A link stored before <see cref="WebsiteLink"/>'s rules that breaks one: staff can only refuse it.
    /// </summary>
    public static readonly Error NotAllowed = new(NotAllowedCode,
        "This link can't be shown to customers. Reject it, and the owner can ask for another.",
        StatusCodes.Status422UnprocessableEntity);
}
