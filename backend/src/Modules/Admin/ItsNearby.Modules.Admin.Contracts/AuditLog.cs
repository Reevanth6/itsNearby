using System.Data.Common;

namespace ItsNearby.Modules.Admin.Contracts;

/// <summary>
/// Writes the audit log (ARC-05.1, OPS-01.1, 03 §3.11) in the caller's transaction, on the caller's connection: the
/// action can't commit without its row, and the caller never waits for a second pooled connection while it holds a
/// lock. Only Admin writes <c>admin.audit_events</c> (ARC-02.3); other modules call this.
/// </summary>
public interface IAuditLog
{
    /// <summary>
    /// Refuses an action or category that isn't in <see cref="AuditActions"/> or <see cref="AuditCategories"/> and a
    /// diff with a property outside the allowlist; masks contact details in the reason text (security ST-090 S-1).
    /// </summary>
    Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken ct);
}

/// <summary>One audited action. <see cref="Diff"/> holds ids, statuses, reason codes and counts only.</summary>
public sealed record AuditEntry(string Action, string Category, string TargetType, Guid? TargetId, AuditActor Actor,
    Guid CorrelationId)
{
    public Guid? BusinessId { get; init; }
    public Guid? BranchId { get; init; }
    public string? ReasonCode { get; init; }
    public string? ReasonText { get; init; }
    public object? Diff { get; init; }
}

/// <summary>Who did it (OPS-01.1): never a phone or a name; the IP only as the server's HMAC.</summary>
public sealed record AuditActor(string Type, Guid? Id, string? Role, byte[]? IpHash, string? UserAgent)
{
    public const string UserType = "USER";
    public const string ServiceType = "SERVICE";
    public const string SystemType = "SYSTEM";

    /// <summary>A signed-in person acting through a request.</summary>
    public static AuditActor User(Guid userId, string? role, byte[]? ipHash, string? userAgent) =>
        new(UserType, userId, role, ipHash, userAgent);

    /// <summary>
    /// A job or consumer acting on someone's request, such as an account deletion (security review ST-090 S-2):
    /// the user who started it, when there is one.
    /// </summary>
    public static AuditActor Service(Guid? onBehalfOfUserId) => new(ServiceType, onBehalfOfUserId, null, null, null);

    /// <summary>Scheduled work no user started (expiry, retention, sweeps).</summary>
    public static AuditActor System { get; } = new(SystemType, null, null, null, null);
}

/// <summary>
/// The signed-in person behind the current request, as an audit actor: their id, the request's IP as the server's
/// HMAC (the same hash Identity's sessions keep) and its user agent. Outside a request it names the user only.
/// </summary>
public interface IAuditActors
{
    AuditActor CurrentUser(Guid userId);

    /// <summary>The request's correlation id (ARC-03.1), or a new one outside a request.</summary>
    Guid CurrentCorrelationId();
}

/// <summary>What an audit row is about (<c>target_type</c>).</summary>
public static class AuditTargets
{
    public const string User = "USER";
    public const string Session = "SESSION";
    public const string SessionFamily = "SESSION_FAMILY";
    public const string DeletionRequest = "DELETION_REQUEST";
    public const string Claim = "CLAIM";
    public const string Business = "BUSINESS";
    public const string Branch = "BRANCH";
    public const string Evidence = "EVIDENCE";
    public const string StaffFactor = "STAFF_FACTOR";
    public const string Grievance = "GRIEVANCE";
    public const string ReportCase = "REPORT_CASE";
    public const string StarterRead = "STARTER_READ";
}

/// <summary>03 §1.6 / §3.11 categories; the table's CHECK holds the same list.</summary>
public static class AuditCategories
{
    public const string General = "GENERAL";
    public const string Security = "SECURITY";
    public const string Financial = "FINANCIAL";
    public const string Privacy = "PRIVACY";
    public const string Moderation = "MODERATION";
    public const string Ownership = "OWNERSHIP";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { General, Security, Financial, Privacy, Moderation, Ownership };
}

/// <summary>
/// The audited actions (03 §3.11's minimum set, as they are built). A new action is added here, so a misspelt one
/// fails a test, not production.
/// </summary>
public static class AuditActions
{
    public const string AuthLogin = "AUTH_LOGIN";
    public const string AuthStepUp = "AUTH_STEPUP";
    public const string RoleGranted = "ROLE_GRANTED";
    public const string RoleRevoked = "ROLE_REVOKED";
    public const string ClaimDecided = "CLAIM_DECIDED";
    public const string ClaimAppealDecided = "CLAIM_APPEAL_DECIDED";
    public const string EvidenceViewed = "EVIDENCE_VIEWED";
    public const string AccountDeleted = "ACCOUNT_DELETED";
    public const string SessionRevoked = "SESSION_REVOKED";
    public const string AccountDeletionRequested = "ACCOUNT_DELETION_REQUESTED";
    public const string DataExportRequested = "DATA_EXPORT_REQUESTED";
    public const string DataExportCreated = "DATA_EXPORT_CREATED";

    /// <summary>The person fetched their data file (ST-115, S-10).</summary>
    public const string DataExportDownloaded = "DATA_EXPORT_DOWNLOADED";
    public const string ClaimCreated = "CLAIM_CREATED";
    public const string ClaimSubmitted = "CLAIM_SUBMITTED";
    public const string ClaimWithdrawn = "CLAIM_WITHDRAWN";
    public const string ClaimResponded = "CLAIM_RESPONDED";
    public const string ClaimAppealed = "CLAIM_APPEALED";
    public const string ClaimExpired = "CLAIM_EXPIRED";
    public const string EvidenceAttached = "EVIDENCE_ATTACHED";
    public const string EvidencePurged = "EVIDENCE_PURGED";

    /// <summary>BUG-106 (DEC-128): staff deleted a claim's file that shows an Aadhaar number (API-90.2b, PRIVACY).</summary>
    public const string EvidenceDeleted = "EVIDENCE_DELETED";

    /// <summary>DEC-099 (ST-116): a claim's notes, replies and appeal reasons went, with its papers.</summary>
    public const string ClaimWordsDeleted = "CLAIM_WORDS_DELETED";

    /// <summary>ST-053 §28.1 A9: the claimant took a file off a claim before review (API-40.19b).</summary>
    public const string EvidenceRemoved = "EVIDENCE_REMOVED";
    public const string BusinessArchived = "BUSINESS_ARCHIVED";

    /// <summary>A business lost its last owner (BUG-032): both status changes, and counts of what went.</summary>
    public const string BusinessUnmanaged = "BUSINESS_UNMANAGED";
    public const string StaffFactorEnrolled = "STAFF_FACTOR_ENROLLED";
    public const string StaffFactorLocked = "STAFF_FACTOR_LOCKED";

    /// <summary>A wrong authenticator code short of a lock: guesses leave a trace before the fifth.</summary>
    public const string StaffFactorCodeRefused = "STAFF_FACTOR_CODE_REFUSED";
    public const string StaffFactorRevoked = "STAFF_FACTOR_REVOKED";
    public const string StaffEnrolmentCodeIssued = "STAFF_ENROLMENT_CODE_ISSUED";
    public const string CaseAssigned = "CASE_ASSIGNED";
    public const string RoleGrantSkipped = "ROLE_GRANT_SKIPPED";
    public const string CaseEscalated = "CASE_ESCALATED";
    public const string ClaimLinked = "CLAIM_LINKED";

    /// <summary>The grievance queue (LEG-01, API-90.21; ST-080 design §10).</summary>
    public const string GrievanceAssigned = "GRIEVANCE_ASSIGNED";
    public const string GrievanceAcknowledged = "GRIEVANCE_ACKNOWLEDGED";
    public const string GrievanceDecided = "GRIEVANCE_DECIDED";
    public const string GrievanceContactRevealed = "GRIEVANCE_CONTACT_REVEALED";

    /// <summary>01 §4.5 (DEC-050): a verified branch's public numbers changed; counts only, never a number.</summary>
    public const string BranchPhonesChanged = "BRANCH_PHONES_CHANGED";

    /// <summary>API-40.13, API-40.14 (ST-051 design §16.2): a branch's owner published, hid or archived it.</summary>
    public const string BranchPublished = "BRANCH_PUBLISHED";
    public const string BranchUnpublished = "BRANCH_UNPUBLISHED";
    public const string BranchArchived = "BRANCH_ARCHIVED";

    /// <summary>ST-051 slice 5 (design §31): staff accepted or rejected a flagged location (MODERATION).</summary>
    public const string BranchLocationCleared = "BRANCH_LOCATION_CLEARED";
    public const string BranchLocationRejected = "BRANCH_LOCATION_REJECTED";

    /// <summary>ST-051 slice 5 (design §31, security S-16): a phone flag marked as checked (OWNERSHIP).</summary>
    public const string BranchContactReviewCleared = "BRANCH_CONTACT_REVIEW_CLEARED";

    /// <summary>
    /// ST-053 (DEC-054 item 4, security ST-053 S-8): a branch's weekly hours replaced (API-40.10), a special-hours row
    /// added, ended or deleted (API-40.11), and a business's operational status changed (API-40.15). Counts, kinds
    /// and codes only: never the times, the dates' note or free text.
    /// </summary>
    public const string BranchHoursChanged = "BRANCH_HOURS_CHANGED";
    public const string SpecialHoursChanged = "SPECIAL_HOURS_CHANGED";
    public const string BusinessOperationalStatusChanged = "BUSINESS_OPERATIONAL_STATUS_CHANGED";

    /// <summary>
    /// ST-053 slice b0 (API-40.4, DEC-055, design §22.4): a verified business's profile changed, and a rename asked
    /// for or withdrawn. The changed fields as codes only, never a value.
    /// </summary>
    public const string BusinessProfileChanged = "BUSINESS_PROFILE_CHANGED";
    public const string BusinessRenameRequested = "BUSINESS_RENAME_REQUESTED";
    public const string BusinessRenameWithdrawn = "BUSINESS_RENAME_WITHDRAWN";

    /// <summary>ST-053 slice b0b (design §21.3): staff decided a rename; field codes and a reason code.</summary>
    public const string BusinessRenameApproved = "BUSINESS_RENAME_APPROVED";
    public const string BusinessRenameRejected = "BUSINESS_RENAME_REJECTED";

    /// <summary>ST-053 slice b0b: a staff decision met a business no longer VERIFIED and dropped its rename.</summary>
    public const string BusinessRenameDropped = "BUSINESS_RENAME_DROPPED";

    /// <summary>
    /// ST-121 (DEC-107): staff approved or refused a business's link, or stopped showing an approved one (MODERATION).
    /// Dropped: it still waited when the last owner left. A reason code and the staff note, never the link.
    /// </summary>
    public const string BusinessWebsiteApproved = "BUSINESS_WEBSITE_APPROVED";
    public const string BusinessWebsiteRejected = "BUSINESS_WEBSITE_REJECTED";
    public const string BusinessWebsiteRemoved = "BUSINESS_WEBSITE_REMOVED";
    public const string BusinessWebsiteDropped = "BUSINESS_WEBSITE_DROPPED";

    /// <summary>
    /// ST-081 slice 2 (OPS-01.3, API-90.14): staff suspended a business or a branch, or lifted it (MODERATION).
    /// </summary>
    public const string BusinessSuspended = "BUSINESS_SUSPENDED";
    public const string BusinessReinstated = "BUSINESS_REINSTATED";
    public const string BranchSuspended = "BRANCH_SUSPENDED";
    public const string BranchReinstated = "BRANCH_REINSTATED";

    /// <summary>
    /// API-90.15: an admin looked a phone number up (PRIVACY; who was found, never the number), and locked or unlocked
    /// a person (SECURITY; how many sessions ended).
    /// </summary>
    public const string UserLookedUp = "USER_LOOKED_UP";
    public const string UserLocked = "USER_LOCKED";
    public const string UserUnlocked = "USER_UNLOCKED";

    /// <summary>ST-071 (API-90.8): staff closed a report case, or asked its shop again (MODERATION).</summary>
    public const string ReportDecided = "REPORT_DECIDED";
    public const string ReportShopAsked = "REPORT_SHOP_ASKED";

    /// <summary>
    /// ST-083: an operator stored a file of the map; how many listings it set out to add, change and end.
    /// </summary>
    public const string StarterListingsRead = "STARTER_LISTINGS_READ";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        AuthLogin, AuthStepUp, RoleGranted, RoleRevoked, ClaimDecided, ClaimAppealDecided, EvidenceViewed,
        AccountDeleted, SessionRevoked, AccountDeletionRequested, DataExportRequested, DataExportCreated,
        DataExportDownloaded,
        ClaimCreated, ClaimSubmitted, ClaimWithdrawn, ClaimResponded, ClaimAppealed, ClaimExpired, EvidenceAttached,
        EvidencePurged, ClaimWordsDeleted, BusinessArchived, BusinessUnmanaged, StaffFactorEnrolled, StaffFactorLocked,
        StaffFactorCodeRefused, StaffFactorRevoked,
        StaffEnrolmentCodeIssued, CaseAssigned, RoleGrantSkipped, CaseEscalated, ClaimLinked, GrievanceAssigned,
        GrievanceAcknowledged, GrievanceDecided, GrievanceContactRevealed, BranchPhonesChanged, BranchPublished,
        BranchUnpublished, BranchArchived, BranchLocationCleared, BranchLocationRejected, BranchContactReviewCleared,
        BranchHoursChanged, SpecialHoursChanged, BusinessOperationalStatusChanged, BusinessProfileChanged,
        BusinessRenameRequested, BusinessRenameWithdrawn, BusinessRenameApproved, BusinessRenameRejected,
        BusinessRenameDropped, BusinessWebsiteApproved, BusinessWebsiteRejected, BusinessWebsiteRemoved,
        BusinessWebsiteDropped, EvidenceRemoved, EvidenceDeleted, BusinessSuspended, BusinessReinstated,
        BranchSuspended, BranchReinstated, UserLookedUp, UserLocked, UserUnlocked, ReportDecided, ReportShopAsked,
        StarterListingsRead
    };
}
