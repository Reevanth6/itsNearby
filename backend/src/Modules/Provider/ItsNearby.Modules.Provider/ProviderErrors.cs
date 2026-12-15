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

    /// <summary>API-40.20: one document and one storefront photo before a claim is submitted.</summary>
    public static readonly Error EvidenceRequired = new(EvidenceRequiredCode,
        "Add a business document and a storefront photo before you submit.", StatusCodes.Status422UnprocessableEntity);

    /// <summary>The file was not scanned clean yet, was blocked, or isn't claim evidence of the right kind.</summary>
    public static readonly Error EvidenceNotReady = new(EvidenceNotReadyCode,
        "That file can't be used yet: wait for its check to finish, or upload another.",
        StatusCodes.Status422UnprocessableEntity);

    public const string AppealNotAllowedCode = "appeal_not_allowed";

    /// <summary>PROV-03.2: once per rejection, within the appeal window.</summary>
    public static readonly Error AppealNotAllowed = new(AppealNotAllowedCode,
        "This decision can't be appealed: its appeal window has passed, it was appealed already, or "
        + "another claim has verified the business.",
        StatusCodes.Status422UnprocessableEntity);

    public static readonly Error EvidenceLimit = new(ErrorCodes.Conflict,
        "A claim holds at most 5 evidence items.", StatusCodes.Status409Conflict);

    public static readonly Error EvidenceAttached = new(ErrorCodes.Conflict,
        "That file is already attached to this claim.", StatusCodes.Status409Conflict);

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

    public static Error Validation(string message) =>
        new(ErrorCodes.ValidationFailed, message, StatusCodes.Status400BadRequest);

    /// <summary>DEC-032: phone- or email-shaped text in a public field.</summary>
    public static Error ContactDetails(string field) => new(ContactDetailsNotAllowed,
        $"{field} can't hold a phone number, an email address or a chat link. Add contacts to a branch instead.",
        StatusCodes.Status422UnprocessableEntity);
}
