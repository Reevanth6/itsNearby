using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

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
        (ClaimStatuses.InfoRequested, ClaimStatuses.Expired, ClaimActor.System),
        // Never sent in, 90 days after it was started (DEC-099, PROVISIONAL).
        (ClaimStatuses.Draft, ClaimStatuses.Expired, ClaimActor.System)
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
/// API-40.21 ClaimDto, as the claimant sees it: each evidence's type and status, never its file or reference
/// (design §6), and every status as SUBMITTED once the claim was turned down for suspected fraud (DEC-068). An
/// approved or a rejected claim, and one whose appeal was upheld, carries the reviewer's note to the claimant as
/// <c>decisionNote</c> (PROV-03.1, UX-AD-03, BUG-045); a request for information carries it as
/// <c>infoRequested</c> (<see cref="ClaimMessages"/>). Staff-only notes never appear.
/// The deadlines and why an appeal is closed come from the rules the server applies (ST-053 §28.4, UX U30, U36):
/// <c>submitBy</c> while DRAFT (DEC-099: closed after it, its papers and words deleted), <c>respondBy</c> while
/// INFO_REQUESTED, <c>appealBy</c> while appealable, <c>appealClosedReason</c> (<see cref="AppealClosedReasons"/>)
/// while REJECTED and not appealable. <c>listingDraft</c> is there exactly while the claim takes one (PROV-02.1,
/// ST-119 design §4.3).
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
    string? DecisionNote,
    string? InfoRequested,
    bool Appealable,
    DateTimeOffset? SubmitBy,
    DateTimeOffset? RespondBy,
    DateTimeOffset? AppealBy,
    string? AppealClosedReason,
    IReadOnlyList<ClaimHistoryDto> History,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ListingDraftDto? ListingDraft);

/// <summary>
/// Why a rejected claim can't be appealed (PROV-03.2): appealed once, its business verified, or too late.
/// </summary>
public static class AppealClosedReasons
{
    public const string Appealed = "APPEALED";
    public const string BusinessVerified = "BUSINESS_VERIFIED";
    public const string WindowPassed = "WINDOW_PASSED";
}

/// <summary>
/// A claim in the claimant's list (API-40.21); <c>Appealable</c> as the claim's read says (UX U61), and
/// <c>HasMessage</c> while that read has a note of our staff's, so that a page can lead to it (BUG-045).
/// </summary>
public sealed record ClaimSummaryDto(Guid Id, string Status, string ClaimType, ClaimTargetDto Target,
    DateTimeOffset CreatedAt, bool Appealable, bool HasMessage);

/// <summary>
/// The evidence a submission needs (API-40.20 default, A-02/OD-09 PROVISIONAL, DEC-032): one document and one
/// storefront photo, or a work photo while the business has no shop (DEC-106, DEC-108). The business-phone OTP joins
/// the second group with ST-051.
/// </summary>
public static class EvidenceRules
{
    private static readonly RequiredEvidenceDto Document = new("DOCUMENT",
        ["GST_CERTIFICATE", "SHOP_ESTABLISHMENT_LICENSE", "UTILITY_BILL", "TRADE_LICENSE", "UDYAM_REGISTRATION"]);

    private static readonly IReadOnlyList<RequiredEvidenceDto> RequiredOfAShop =
        [Document, new("PRESENCE", [EvidenceTypes.StorefrontPhoto])];

    private static readonly IReadOnlyList<RequiredEvidenceDto> RequiredWithoutAShop =
        [Document, new("PRESENCE", [EvidenceTypes.StorefrontPhoto, EvidenceTypes.WorkPhoto])];

    /// <summary>
    /// What a claim needs. A photo of tools shows nothing about a shop, so it can't stand in for the photo of one
    /// that is on record (ST-120 design §2): <paramref name="needsShopPhoto"/> is <see cref="NeedsShopPhotoSql"/>'s
    /// answer.
    /// </summary>
    public static IReadOnlyList<RequiredEvidenceDto> RequiredFor(bool needsShopPhoto) =>
        needsShopPhoto ? RequiredOfAShop : RequiredWithoutAShop;

    /// <summary>
    /// ST-120 (DEC-108): true when the claimed business has a branch customers can visit, a draft included, an
    /// archived one not. Reads the alias <c>claim</c>.
    /// </summary>
    public const string HasShopSql = """
        EXISTS (SELECT 1 FROM provider.branches shop
                WHERE shop.business_id = claim.business_id AND shop.location_type <> 'SERVICE_AREA_ONLY'
                  AND shop.status <> 'ARCHIVED')
        """;

    /// <summary>
    /// ST-120: true when only a storefront photo will do. Also for every VERIFIED business, whose claims can't win any
    /// more (D038): a rival whose old claim is still readable would learn from it when the owner prepares a shop
    /// (security review ST-120 S-2). Reads the alias <c>claim</c>.
    /// </summary>
    public const string NeedsShopPhotoSql = $"({HasShopSql} OR {ClaimAppeals.BusinessVerifiedSql})";

    /// <summary>
    /// At most this many evidence items in one submission (PROV-02.3): a draft's, a reply's since its information
    /// request, or an appeal's since the rejection (ST-093, DEC-066).
    /// </summary>
    public const int MaximumPerSubmission = 5;

    /// <summary>
    /// ST-093 (DEC-066): when the claim's current round of files began, so a round counts and removes only its own:
    /// an INFO_REQUESTED or REJECTED claim's latest move into that status (the request, or the rejection); NULL for
    /// any other status (a draft's files are one round). Reads the alias <c>claim</c>. The history row's time is the
    /// database's <c>now()</c> and a file's <c>created_at</c> is <c>clock_timestamp()</c> after the claim lock
    /// (<c>ClaimEvidenceService</c>), so a file attached just after the move is never placed before it. A claim with
    /// no such row (none should exist) falls back to its creation.
    /// </summary>
    public const string RoundStartedAtSql = """
        CASE WHEN claim.status IN ('INFO_REQUESTED', 'REJECTED') THEN
          coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                    WHERE history.claim_id = claim.id AND history.to_status = claim.status), claim.created_at)
        END
        """;

    /// <summary>
    /// DEC-068 (PROV-03.1, security ST-093 S-5): an evidence item's status as the claimant may read it. Once a claim
    /// was turned down for SUSPECTED_FRAUD, every item reads SUBMITTED, accepted ones too, so nothing tells which
    /// document wasn't believed. Read from the append-only history, as an appeal's decision replaces the claim's own
    /// reason. Reads the alias <c>evidence</c>; staff read the real status (API-90.2).
    /// </summary>
    public const string ClaimantStatusSql = """
        CASE WHEN EXISTS (SELECT 1 FROM provider.claim_status_history history
                          WHERE history.claim_id = evidence.claim_id AND history.to_status = 'REJECTED'
                            AND history.reason_code = 'SUSPECTED_FRAUD')
             THEN 'SUBMITTED' ELSE evidence.status END
        """;

    /// <summary>
    /// True when the claimant may add or remove files in the claim's current round (API-40.19, API-40.19b): a draft,
    /// a claim asked for more, or a rejected one they can still appeal (ST-093).
    /// </summary>
    public static bool IsOpenRound(string status, bool isAppealable) =>
        status is ClaimStatuses.Draft or ClaimStatuses.InfoRequested
        || (status == ClaimStatuses.Rejected && isAppealable);

    /// <summary>True when the attached types hold one of each required group (API-40.20).</summary>
    public static bool AreMetBy(IReadOnlyCollection<string> attachedTypes, bool needsShopPhoto) =>
        RequiredFor(needsShopPhoto).All(group => group.AnyOf.Any(attachedTypes.Contains));
}

/// <summary>Evidence types a claimant attaches today (03 §3.2 <c>claim_evidence.evidence_type</c>).</summary>
public static class EvidenceTypes
{
    public const string GstCertificate = "GST_CERTIFICATE";
    public const string StorefrontPhoto = "STOREFRONT_PHOTO";

    /// <summary>ST-120 (DEC-106): the claimant's tools, or them at work, from someone who has no shop.</summary>
    public const string WorkPhoto = "WORK_PHOTO";

    /// <summary>
    /// Each one is a file. BUSINESS_PHONE_OTP waits for branch phones (ST-051) and OTHER for the moderator's request
    /// (slice 3), so neither is accepted yet.
    /// </summary>
    public static readonly IReadOnlySet<string> Attachable = new HashSet<string>(
        EvidenceRules.RequiredFor(needsShopPhoto: false).SelectMany(group => group.AnyOf));

    /// <summary>A photo must be a photo; documents may also be PDFs.</summary>
    public static bool AcceptsMimeType(string evidenceType, string mimeType) =>
        evidenceType is not (StorefrontPhoto or WorkPhoto) || mimeType.StartsWith("image/", StringComparison.Ordinal);
}

/// <summary>API-40.19 request. A reference is a GSTIN, given only with a GST certificate.</summary>
public sealed record AttachEvidenceRequest(string? EvidenceType, Guid? MediaAssetId, string? Reference);

/// <summary>
/// One evidence item as the claimant sees it: never the file, its key or the reference. <c>DeletedReason</c> tells them
/// that staff deleted the file and why (<see cref="EvidencePurgeReasons"/>, DEC-128); such a file counts for nothing.
/// </summary>
public sealed record ClaimEvidenceDto(Guid Id, string EvidenceType, string Status, bool HasReference,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DeletedReason = null);

/// <summary>The GSTIN pattern of API-40.19.</summary>
public static partial class Gstin
{
    [GeneratedRegex("^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$")]
    private static partial Regex Pattern();

    public static bool IsValid(string value) => Pattern().IsMatch(value);
}
