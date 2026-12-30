using System.Globalization;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Provider;

/// <summary>Provider errors (03 §4.2). Anything the caller may not see is the same 404 as anything missing.</summary>
public static class ProviderErrors
{
    public const string DuplicateBusinessSuspected = "duplicate_business_suspected";
    public const string ClaimAlreadyOpen = "claim_already_open";
    public const string OwnershipTransferRequired = "ownership_transfer_required";
    public const string ContactDetailsNotAllowed = "contact_details_not_allowed";

    public const string EvidenceRequiredCode = "evidence_required";
    public const string EvidenceNotReadyCode = "evidence_not_ready";

    /// <summary>API-40.20: one document and one photo (<see cref="EvidenceRules.RequiredFor"/>).</summary>
    public static readonly Error EvidenceRequired = new(EvidenceRequiredCode,
        "Add each kind of evidence in requiredEvidence before you submit.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>The file was not scanned clean yet, was blocked, or isn't claim evidence of the right kind.</summary>
    public static readonly Error EvidenceNotReady = new(EvidenceNotReadyCode,
        "That file can't be used yet: wait for its check to finish, or upload another.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>
    /// ST-120 (DEC-108): a photo of tools can't stand in for a shop on record. The claim changed since it was read, as
    /// its <c>requiredEvidence</c> named no such photo, so it is a 422: the web and the app read the claim again.
    /// </summary>
    public static readonly Error WorkPhotoNotTaken = new(ErrorCodes.InvalidStateTransition,
        "A WORK_PHOTO is for a business without a shop: add a STOREFRONT_PHOTO.",
        StatusCodes.Status422UnprocessableEntity);

    public const string AppealNotAllowedCode = "appeal_not_allowed";

    /// <summary>PROV-03.2: once per rejection, within the appeal window.</summary>
    public static readonly Error AppealNotAllowed = new(AppealNotAllowedCode,
        "This decision can't be appealed: its appeal window has passed, it was appealed already, or "
        + "another claim has verified the business.",
        StatusCodes.Status422UnprocessableEntity);

    public static readonly Error EvidenceLimit = new(ErrorCodes.Conflict,
        $"One submission holds at most {EvidenceRules.MaximumPerSubmission} evidence items: a draft, a reply or an "
        + "appeal.", StatusCodes.Status409Conflict);

    public static readonly Error EvidenceAttached = new(ErrorCodes.Conflict,
        "That file is already attached to this claim.", StatusCodes.Status409Conflict);

    /// <summary>API-40.19b: staff have opened the file, so it stays with the claim (ST-053 §28.1 A9).</summary>
    public static readonly Error EvidenceReviewed = new(ErrorCodes.Conflict,
        "That file has been opened for review and can't be removed.", StatusCodes.Status409Conflict);

    /// <summary>D037: the business has no owner, so nobody edits it until someone claims it (BUG-032).</summary>
    public static readonly Error Unmanaged = new(ProviderRefusals.UnmanagedCode,
        "This business has no owner now. It can be changed once someone has claimed it.",
        StatusCodes.Status422UnprocessableEntity);

    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such business or claim.",
        StatusCodes.Status404NotFound);

    public static readonly Error ClaimOpen = new(ClaimAlreadyOpen,
        "You already have an open claim on this business.", StatusCodes.Status409Conflict);

    /// <summary>PROV-01.3: at most 3 open claims per user.</summary>
    public static readonly Error TooManyOpenClaims = new(ErrorCodes.Conflict,
        "You have 3 open claims. Withdraw one, or wait for a decision, before you open another.",
        StatusCodes.Status409Conflict);

    /// <summary>PROV-01.2, D038: a VERIFIED listing changes hands only by an ownership transfer (V2).</summary>
    public static readonly Error TransferRequired = new(OwnershipTransferRequired,
        "This business is already verified. Its owner can add you, or you can ask for an ownership transfer.",
        StatusCodes.Status409Conflict);

    public static readonly Error InvalidTransition = new(ErrorCodes.InvalidStateTransition,
        "The claim can't do that in its current state.", StatusCodes.Status422UnprocessableEntity);

    /// <summary>API-01.3: If-Match names an older version.</summary>
    public static readonly Error VersionConflict = new(ErrorCodes.VersionConflict,
        "The business changed since you read it. Read it again and retry.",
        StatusCodes.Status412PreconditionFailed);

    public const string LocationAccuracyTooLowCode = "location_accuracy_too_low";
    public const string BranchLimitReachedCode = "branch_limit_reached";
    public const string PublicLocationNotAllowedCode = "public_location_not_allowed";
    public const string CoverageOutsideServiceRegionCode = "coverage_outside_service_region";
    public const string LocalityBoundaryMissingCode = "locality_boundary_missing";
    public const string ServiceAreaTooSmallCode = "service_area_too_small";

    public static readonly Error BranchNotFound = new(ErrorCodes.NotFound, "No such branch.",
        StatusCodes.Status404NotFound);

    public static readonly Error BranchVersionConflict = new(ErrorCodes.VersionConflict,
        "The branch changed since you read it. Read it again and retry.", StatusCodes.Status412PreconditionFailed);

    /// <summary>J04 (ST-081 design §4.1): every provider write to a business or branch that staff suspended.</summary>
    public static readonly Error Suspended = new(ErrorCodes.InvalidStateTransition, ProviderRefusals.Suspended,
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>01 §4.4: a GPS fix worse than the limit; the phone tries again.</summary>
    public static Error LocationAccuracyTooLow(int maximumMetres) => new(LocationAccuracyTooLowCode,
        $"The location must be accurate to {maximumMetres} m. Try again outside or near a window.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>PROV-04.2 (OD-12).</summary>
    public static Error BranchLimitReached(int maximum) => new(BranchLimitReachedCode,
        $"A business can have up to {maximum} branches. Archive one to add another.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>API-40.6: a service-area branch shows no shop address (LOC-05).</summary>
    public static readonly Error PublicLocationNotAllowed = new(PublicLocationNotAllowedCode,
        "A service-area branch has no public address: send privateAddress instead.",
        StatusCodes.Status400BadRequest);

    /// <summary>DB-02.3: every point inside the Bengaluru service region.</summary>
    public static readonly Error CoverageOutsideServiceRegion = new(CoverageOutsideServiceRegionCode,
        "itsNearby covers Bengaluru for now. Choose a location inside Bengaluru.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>07 SQ-8: coverage is built only from localities with a mapped boundary (design §15.2).</summary>
    public static Error LocalityBoundaryMissing(string localityName) => new(LocalityBoundaryMissingCode,
        $"{localityName} can't be used as an area yet. Choose a distance around your locality instead.",
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>Security review ST-051 S-4: a service-area polygon too small to hide where the provider is.</summary>
    public static Error ServiceAreaTooSmall(double minimumKm2) => new(ServiceAreaTooSmallCode,
        string.Create(CultureInfo.InvariantCulture,
            $"Draw an area of at least {minimumKm2:0.#} km², or choose a distance instead."),
        StatusCodes.Status422UnprocessableEntity);

    /// <summary>Design §13: an address-only save while the geocoder is down; the owner can use GPS instead.</summary>
    public static readonly Error GeocoderUnavailable = new(ErrorCodes.DependencyUnavailable,
        "Addresses can't be looked up right now. If you're at the shop, use your location instead.",
        StatusCodes.Status503ServiceUnavailable);

    /// <summary>01 §4.4: the caller's address look-ups for today are used up; GPS still works.</summary>
    public static Error GeocodeLimitReached(int maximumPerDay) => new(ErrorCodes.RateLimited,
        $"You can look up {maximumPerDay} addresses a day. Try again tomorrow, or use your location at the shop.",
        StatusCodes.Status429TooManyRequests);

    /// <summary>
    /// Security review ST-051 S-7: address look-up is for someone adding or moving a shop, so a caller with no business
    /// role and no draft of their own is refused. No resource is named, so there is no existence to hide (ID-03.1).
    /// </summary>
    public static readonly Error AddressLookupNotAllowed = new(ErrorCodes.Forbidden,
        "Address look-up is for adding or moving your shop's location.", StatusCodes.Status403Forbidden);

    /// <summary>
    /// ID-03.1: the caller may edit the branch (its BRANCH_MANAGER) but not publish, hide or archive it, which is the
    /// business's (design §16.2). They know it exists, so 403, not 404.
    /// </summary>
    public static readonly Error BranchPublicationForbidden = new(ErrorCodes.Forbidden,
        "Only the business's owner can publish, hide or archive its branches.", StatusCodes.Status403Forbidden);

    /// <summary>API-40.13: every check the branch fails, as <c>errors[]</c>.</summary>
    public static Error PublishBlocked(IReadOnlyList<FieldError> errors) => new(ErrorCodes.InvalidStateTransition,
        "The branch can't be published yet. Fix the items listed and publish again.",
        StatusCodes.Status422UnprocessableEntity)
    { Errors = errors };

    /// <summary>API-40.14, SM-04: only a published branch can be hidden.</summary>
    public static readonly Error BranchNotPublished = new(ErrorCodes.InvalidStateTransition,
        "Only a published branch can be unpublished.", StatusCodes.Status422UnprocessableEntity);

    public static Error Validation(string message) =>
        new(ErrorCodes.ValidationFailed, message, StatusCodes.Status400BadRequest);

    /// <summary>
    /// A 400 about one field, with it in <c>errors[]</c> (03 §4.2), so a form shows the problem under that field
    /// (ST-053 design §17.3, AC-b7).
    /// </summary>
    public static Error FieldValidation(string field, string code, string message) =>
        Validation(message) with { Errors = [new FieldError(field, code, message)] };

    /// <summary>DEC-032: phone- or email-shaped text in a public field, named in <c>errors[]</c>.</summary>
    public static Error ContactDetails(string field)
    {
        var message = $"{field} can't hold a phone number, an email address or a chat link. "
                      + "Add contacts to a branch instead.";
        return new Error(ContactDetailsNotAllowed, message, StatusCodes.Status422UnprocessableEntity)
        {
            Errors = [new FieldError(field, ContactDetailsNotAllowed, message)]
        };
    }
}

/// <summary>The lower-case codes of a provider field's problem in <c>errors[]</c> (03 §4.2).</summary>
public static class ProviderFieldCodes
{
    public const string TooShort = "too_short";
    public const string TooLong = "too_long";
    public const string Invalid = "invalid";
    public const string HttpsRequired = "https_required";
}
