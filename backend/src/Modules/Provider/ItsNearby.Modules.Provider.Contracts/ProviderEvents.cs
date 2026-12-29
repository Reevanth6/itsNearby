namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>Public contract of the Provider module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class ProviderEvents
{
    public const string Module = "Provider";

    /// <summary>A business was created, as a draft (03 §2 Provider events).</summary>
    public const string BusinessCreated = "BusinessCreated";

    /// <summary>
    /// A claim was submitted for review (EVT-06): the admin queue and the claimant's receipt consume it.
    /// </summary>
    public const string ClaimSubmitted = "ClaimSubmitted";

    /// <summary>
    /// Claim evidence passed its retention (OD-11): Media deletes the files, which no claim holds any longer.
    /// </summary>
    public const string ClaimEvidencePurged = "ClaimEvidencePurged";

    /// <summary>
    /// A claim was approved and its business is VERIFIED (EVT-07): Identity grants the claimant OWNER, Search shows
    /// the badge (03 §1.2).
    /// </summary>
    public const string ProviderVerified = "ProviderVerified";

    /// <summary>A staff decision on a claim (EVT-07): the claimant's notification consumes it (ST-070).</summary>
    public const string ClaimDecided = "ClaimDecided";

    /// <summary>
    /// A moderator moved a claim from the claimant's draft to the listing it duplicates (API-90.4b): the claimant's
    /// notification consumes it (ST-070), naming only the listing (security ST-052 S-13).
    /// </summary>
    public const string ClaimLinked = "ClaimLinked";

    /// <summary>
    /// What a public branch shows changed, or it became public or stopped being public (EVT-09, ST-051 design §16.2):
    /// Search reindexes it and the web refreshes its profile. Never sent for a draft or for the private address.
    /// </summary>
    public const string BranchUpdated = "BranchUpdated";

    /// <summary>
    /// A branch's new location waits for staff (ST-051 slice 5, DEC-053 item 5, security S-15): ST-070 tells the
    /// business's OWNERs, so a real owner notices a takeover. Every write that stores a flagged location sends one.
    /// </summary>
    public const string BranchLocationFlagged = "BranchLocationFlagged";

    /// <summary>
    /// Staff accepted or rejected a flagged location (ST-051 slice 5, DEC-053 item 2): ST-070 tells the owner.
    /// </summary>
    public const string BranchLocationReviewDecided = "BranchLocationReviewDecided";

    /// <summary>
    /// A verified branch's public phone numbers changed (01 §4.5, DEC-050; DEC-053 item 5, security S-15): ST-070
    /// tells the business's OWNERs, so a real owner notices a takeover.
    /// </summary>
    public const string BranchPhonesChanged = "BranchPhonesChanged";

    /// <summary>
    /// A branch's live status was set or cleared (EVT-11, API-40.12; ST-053 design §14, architect F2): Search rewrites
    /// the branch's open-now row and the web refreshes its profile. Not <c>BranchUpdated</c>: nothing the branch
    /// document holds changes, and the branch's version doesn't move (architect F3).
    /// </summary>
    public const string LiveStatusChanged = "LiveStatusChanged";

    /// <summary>
    /// A business's operational status changed (EVT-13, API-40.15; ST-053 design §14, architect F2): its aggregate is
    /// the business, and Search and the web fan out to its public branches, as for <c>ProviderVerified</c>.
    /// </summary>
    public const string BusinessOperationalStatusChanged = "BusinessOperationalStatusChanged";

    /// <summary>
    /// A business lost its last owner (V2-LIF-01.1, 03 §1.3; BUG-032): its aggregate is the business. Search and the
    /// web fan out to its public branches, and Identity ends its staff's roles. A reclaim sends
    /// <see cref="ProviderVerified"/>, not this.
    /// </summary>
    public const string BusinessManagementChanged = "BusinessManagementChanged";

    /// <summary>
    /// Staff approved or rejected a verified business's rename, or met a business no longer verified and dropped it
    /// (ST-053 slice b0b, design §21.3, §24, DEC-055): ST-070 tells the owner, handling each of
    /// <see cref="BusinessRenameOutcomes"/>. No consumer until then; the outbox marks it published, as
    /// <c>BranchLocationReviewDecided</c>.
    /// </summary>
    public const string BusinessRenameDecided = "BusinessRenameDecided";

    /// <summary>
    /// Staff approved or refused the link a verified business asked for, or stopped showing an approved one (ST-121,
    /// DEC-107): ST-070 tells the owner, handling each of <see cref="BusinessWebsiteOutcomes"/>. No consumer until
    /// then, as <see cref="BusinessRenameDecided"/>; customers' pages follow <see cref="BranchUpdated"/>.
    /// </summary>
    public const string BusinessWebsiteDecided = "BusinessWebsiteDecided";
}

/// <summary>
/// LiveStatusChanged (EVT-11, 03 §5): the branch, and the status with its server times, or <see cref="IsCleared"/>
/// with no status; never who set it or a note (ARC-09.1). <see cref="IsCleared"/> is true exactly when
/// <see cref="Status"/> is null, and then <see cref="SetAt"/> and <see cref="ExpiresAt"/> are null too.
/// </summary>
public sealed record LiveStatusChangedPayload(Guid BranchId, string? Status, DateTimeOffset? SetAt,
    DateTimeOffset? ExpiresAt, bool IsCleared);

/// <summary>
/// BusinessOperationalStatusChanged (EVT-13, 03 §5): the business, the statuses before and after, and the owner's
/// reason code; never free text or who made it (ARC-09.1).
/// </summary>
public sealed record BusinessOperationalStatusChangedPayload(Guid BusinessId, string From, string To,
    string ReasonCode);

/// <summary>
/// BusinessManagementChanged: the business, its management status before and after, and the reason code; never who the
/// owner was (ARC-09.1).
/// </summary>
public sealed record BusinessManagementChangedPayload(Guid BusinessId, string From, string To, string ReasonCode);

/// <summary>
/// BusinessRenameDecided: the business, the decision (one of <see cref="BusinessRenameOutcomes"/>) and its reason code;
/// never a name, the staff note or who asked (ARC-09.1).
/// </summary>
public sealed record BusinessRenameDecidedPayload(Guid BusinessId, string Decision, string ReasonCode);

/// <summary>
/// The three values of <see cref="BusinessRenameDecidedPayload.Decision"/> (architect hook review of ST-053 b0b): a
/// consumer handles each one, and treats any other as a fault, never as one of these.
/// </summary>
public static class BusinessRenameOutcomes
{
    /// <summary>The new names are public; the reason code is the staff member's.</summary>
    public const string Approve = "APPROVE";

    /// <summary>The current names stay; the reason code is the staff member's.</summary>
    public const string Reject = "REJECT";

    /// <summary>The business is no longer verified, so the rename was dropped; the reason code is
    /// <see cref="NotVerifiedReason"/>.</summary>
    public const string Drop = "DROP";

    /// <summary>The reason code of <see cref="Drop"/>.</summary>
    public const string NotVerifiedReason = "NOT_VERIFIED";
}

/// <summary>
/// BusinessWebsiteDecided: the business, the decision (one of <see cref="BusinessWebsiteOutcomes"/>) and the staff
/// member's reason code; never a link, the staff note or who asked (ARC-09.1).
/// </summary>
public sealed record BusinessWebsiteDecidedPayload(Guid BusinessId, string Decision, string ReasonCode);

/// <summary>
/// The three values of <see cref="BusinessWebsiteDecidedPayload.Decision"/>: a consumer handles each one, and treats
/// any other as a fault, never as one of these.
/// </summary>
public static class BusinessWebsiteOutcomes
{
    /// <summary>Customers see the link that was asked for.</summary>
    public const string Approve = "APPROVE";

    /// <summary>The link that was asked for is dropped; customers see what they saw before.</summary>
    public const string Reject = "REJECT";

    /// <summary>Customers no longer see the link that was approved.</summary>
    public const string Remove = "REMOVE";
}

/// <summary>
/// BranchLocationFlagged: ids and the flag's reason; never a point, an address or a phone (ARC-09.1).
/// </summary>
public sealed record BranchLocationFlaggedPayload(Guid BranchId, Guid BusinessId, string Reason);

/// <summary>
/// BranchLocationReviewDecided: ids, the decision (<c>CLEAR</c> or <c>REJECT</c>), the staff member's reason code and
/// the flag's reason; never a point, an address, a phone or the staff note (ARC-09.1, DEC-053 item 2).
/// </summary>
public sealed record BranchLocationReviewDecidedPayload(Guid BranchId, Guid BusinessId, string Decision,
    string ReasonCode, string FlagReason);

/// <summary>
/// BranchPhonesChanged: ids, how many public numbers the branch had before and has after, and whether this change
/// passed the 30-day limit, so the branch waits for staff; never a number (ARC-09.1).
/// </summary>
public sealed record BranchPhonesChangedPayload(Guid BranchId, Guid BusinessId, int PhonesBefore, int PhonesAfter,
    bool IsFlagged);

/// <summary>
/// BranchUpdated (EVT-09): ids, what changed (<see cref="BranchChangedFields"/>), the branch's status after the write
/// and its <c>version</c>, so a consumer can ignore an event older than what it already has. Never a value.
/// </summary>
public sealed record BranchUpdatedPayload(Guid BranchId, Guid BusinessId, IReadOnlyList<string> ChangedFields,
    string Status, int SourceVersion);

/// <summary>The names <see cref="BranchUpdatedPayload.ChangedFields"/> uses: public fields only (LOC-05).</summary>
public static class BranchChangedFields
{
    public const string Status = "status";
    public const string Name = "name";
    public const string NameKn = "nameKn";
    public const string Location = "location";
    public const string Locality = "locality";
    public const string ServiceAreas = "serviceAreas";
    public const string Contacts = "contacts";

    /// <summary>API-40.10: the weekly hours (ST-053 design §14).</summary>
    public const string Hours = "hours";

    /// <summary>API-40.11: a special-hours row added, ended or deleted (ST-053 design §14).</summary>
    public const string SpecialHours = "specialHours";

    /// <summary>
    /// API-40.4 (ST-053 design §17.2, architect §18 F2): the business's public fields changed: its name, Kannada name,
    /// description, website or categories. Sent for each published branch; the branch's own version doesn't move.
    /// </summary>
    public const string Business = "business";
}

/// <summary>BusinessCreated: ids only (ARC-09.1).</summary>
public sealed record BusinessCreatedPayload(Guid BusinessId, Guid CreatedByUserId);

/// <summary>ClaimSubmitted (EVT-06): ids, the claim type and the conflict group, if any (ARC-09.1).</summary>
public sealed record ClaimSubmittedPayload(Guid ClaimId, Guid BusinessId, string ClaimType, Guid? ConflictGroupId);

/// <summary>ClaimEvidencePurged: the claimant who uploaded the files, and the files (ids only, ARC-09.1).</summary>
public sealed record ClaimEvidencePurgedPayload(Guid ClaimantUserId, IReadOnlyList<Guid> MediaAssetIds);

/// <summary>
/// ProviderVerified: ids only (ARC-09.1). <see cref="DecidedByUserId"/> is the staff member whose approval grants the
/// role, for the grant's audit row.
/// </summary>
public sealed record ProviderVerifiedPayload(Guid BusinessId, Guid ClaimId, Guid OwnerUserId, Guid DecidedByUserId);

/// <summary>
/// ClaimDecided (EVT-07): the claim, its new status and the reason code; never the note (ARC-09.1). Every staff
/// decision sends one, so <see cref="Status"/> is APPROVED, REJECTED, INFO_REQUESTED, or IN_REVIEW for an upheld
/// appeal; a consumer that tells the claimant handles all four.
/// </summary>
public sealed record ClaimDecidedPayload(Guid ClaimId, Guid BusinessId, Guid ClaimantUserId, string Status,
    string ReasonCode);

/// <summary>ClaimLinked: ids only (ARC-09.1); never the note, the queue or other claims (S-13).</summary>
public sealed record ClaimLinkedPayload(Guid ClaimId, Guid FromBusinessId, Guid ToBusinessId, Guid ClaimantUserId);
