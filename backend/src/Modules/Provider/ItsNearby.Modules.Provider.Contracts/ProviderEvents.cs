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
}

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
