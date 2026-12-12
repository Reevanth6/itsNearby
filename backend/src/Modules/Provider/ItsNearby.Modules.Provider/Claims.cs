namespace ItsNearby.Modules.Provider;

/// <summary>Claim statuses (03 §3.2 <c>provider.claims.status</c>, SM-02).</summary>
public static class ClaimStatuses
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string InReview = "IN_REVIEW";
    public const string InfoRequested = "INFO_REQUESTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Withdrawn = "WITHDRAWN";
    public const string Appealed = "APPEALED";
    public const string Revoked = "REVOKED";
    public const string Expired = "EXPIRED";

    /// <summary>An open claim counts toward the limit of 3 (PROV-01.3, ux_claim_one_open_per_user).</summary>
    public static readonly IReadOnlySet<string> Open =
        new HashSet<string>([Draft, Submitted, InReview, InfoRequested, Appealed]);
}

/// <summary>Claim types (API-40.18): which one follows from the business claimed.</summary>
public static class ClaimTypes
{
    public const string ClaimExisting = "CLAIM_EXISTING";
    public const string NewBusinessVerification = "NEW_BUSINESS_VERIFICATION";
    public const string ReclaimUnmanaged = "RECLAIM_UNMANAGED";
}

/// <summary>The claimant's relationship to the business (API-40.18).</summary>
public static class ClaimRelationships
{
    public static readonly IReadOnlySet<string> All = new HashSet<string>(["OWNER", "AUTHORIZED_REPRESENTATIVE"]);
}

/// <summary>Who moves a claim from one status to another.</summary>
public enum ClaimActor
{
    Claimant,
    Moderator,
    System
}

/// <summary>
/// SM-02 (01 §4.3, 03 §6): every allowed move of a claim, and who may make it. Anything else is
/// <c>422 invalid_state_transition</c>. A claimant may withdraw an open claim at any point before a decision.
/// </summary>
public static class ClaimStateMachine
{
    private static readonly HashSet<(string From, string To, ClaimActor Actor)> Moves =
    [
        (ClaimStatuses.Draft, ClaimStatuses.Submitted, ClaimActor.Claimant),
        (ClaimStatuses.Draft, ClaimStatuses.Withdrawn, ClaimActor.Claimant),
        (ClaimStatuses.Submitted, ClaimStatuses.Withdrawn, ClaimActor.Claimant),
        (ClaimStatuses.InReview, ClaimStatuses.Withdrawn, ClaimActor.Claimant),
        (ClaimStatuses.InfoRequested, ClaimStatuses.Withdrawn, ClaimActor.Claimant),
        (ClaimStatuses.InfoRequested, ClaimStatuses.InReview, ClaimActor.Claimant),
        (ClaimStatuses.Rejected, ClaimStatuses.Appealed, ClaimActor.Claimant),
        (ClaimStatuses.Submitted, ClaimStatuses.InReview, ClaimActor.Moderator),
        (ClaimStatuses.InReview, ClaimStatuses.Approved, ClaimActor.Moderator),
        (ClaimStatuses.InReview, ClaimStatuses.Rejected, ClaimActor.Moderator),
        (ClaimStatuses.InReview, ClaimStatuses.InfoRequested, ClaimActor.Moderator),
        (ClaimStatuses.Appealed, ClaimStatuses.InReview, ClaimActor.Moderator),
        (ClaimStatuses.Approved, ClaimStatuses.Revoked, ClaimActor.Moderator),
        // Approving one claim rejects the others in its conflict group (CONFLICT_RESOLVED, 03 §6).
        (ClaimStatuses.Submitted, ClaimStatuses.Rejected, ClaimActor.System),
        (ClaimStatuses.InReview, ClaimStatuses.Rejected, ClaimActor.System),
        (ClaimStatuses.InfoRequested, ClaimStatuses.Rejected, ClaimActor.System),
        // No answer to an information request in 14 days (PROVISIONAL).
        (ClaimStatuses.InfoRequested, ClaimStatuses.Expired, ClaimActor.System)
    ];

    public static bool CanMove(string from, string to, ClaimActor actor) => Moves.Contains((from, to, actor));
}

/// <summary>API-40.18 request.</summary>
public sealed record CreateClaimRequest(string? ClaimType, Guid? BusinessId, Guid? ExternalPlaceId,
    string? Relationship, string? Note);

/// <summary>The business a claim is on: its id and name.</summary>
public sealed record ClaimTargetDto(Guid BusinessId, string Name);

/// <summary>One status a claim reached, and when (API-40.21 <c>history[]</c>). The reviewer is never named.</summary>
public sealed record ClaimHistoryDto(string Status, DateTimeOffset At);

/// <summary>One kind of evidence a submission needs: any one of the listed types.</summary>
public sealed record RequiredEvidenceDto(string Kind, IReadOnlyList<string> AnyOf);

/// <summary>
/// API-40.21 ClaimDto, as the claimant sees it. Evidence and an information request come with slices 2 and 3;
/// until then the lists are empty and <c>infoRequested</c> is null.
/// </summary>
public sealed record ClaimDto(
    Guid Id,
    string Status,
    string ClaimType,
    string Relationship,
    ClaimTargetDto Target,
    IReadOnlyList<RequiredEvidenceDto> RequiredEvidence,
    IReadOnlyList<ClaimEvidenceDto> Evidence,
    string? DecisionReasonCode,
    string? InfoRequested,
    bool Appealable,
    IReadOnlyList<ClaimHistoryDto> History,
    DateTimeOffset CreatedAt);

/// <summary>One piece of evidence: its type and review status, never its content (slice 2).</summary>
public sealed record ClaimEvidenceDto(Guid Id, string Type, string Status);

/// <summary>A claim in the claimant's list (API-40.21).</summary>
public sealed record ClaimSummaryDto(Guid Id, string Status, string ClaimType, ClaimTargetDto Target,
    DateTimeOffset CreatedAt);

/// <summary>
/// The evidence a submission needs (API-40.20 default, A-02/OD-09 PROVISIONAL, DEC-032): one document and one
/// storefront photo. The business-phone OTP joins the second group with ST-051.
/// </summary>
public static class EvidenceRules
{
    public static readonly IReadOnlyList<RequiredEvidenceDto> Required =
    [
        new("DOCUMENT",
            ["GST_CERTIFICATE", "SHOP_ESTABLISHMENT_LICENSE", "UTILITY_BILL", "TRADE_LICENSE", "UDYAM_REGISTRATION"]),
        new("PRESENCE", ["STOREFRONT_PHOTO"])
    ];
}
