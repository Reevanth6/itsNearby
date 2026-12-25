using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The offer endpoints' problems (03 §4.2; design §23.5). A message names the rule, never the value sent (S-11): a
/// refused contact detail must not come back in the answer or reach a log.
/// </summary>
public static class CatalogErrors
{
    public const string BusinessUnmanaged = ProviderRefusals.UnmanagedCode;
    public const string OfferLimitReachedCode = "offer_limit_reached";
    public const string ItemLimitReachedCode = "item_limit_reached";
    public const string CategoryDirectoryOnly = "category_directory_only";
    public const string CategoryRestricted = "category_restricted";
    public const string CategoryNotAvailable = "category_not_available";
    public const string PriceTypeNotAllowed = "price_type_not_allowed";

    /// <summary>
    /// One answer for a missing offer, a removed one, one of an archived branch, one of another business, and a branch
    /// or item the caller may not use (API-04.2, S-1): the same status and body.
    /// </summary>
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "Not found.", StatusCodes.Status404NotFound);

    public static readonly Error PreconditionRequired = new(ErrorCodes.PreconditionRequired,
        "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired);

    public static readonly Error VersionConflict = new(ErrorCodes.VersionConflict,
        "The offer changed since you read it. Read it again.", StatusCodes.Status412PreconditionFailed);

    public static readonly Error InvalidCursor =
        new(ErrorCodes.InvalidCursor, "Unknown cursor.", StatusCodes.Status400BadRequest);

    /// <summary>S-14: a role holder writes offers only for a VERIFIED, MANAGED business.</summary>
    public static readonly Error Unmanaged = Unprocessable(BusinessUnmanaged,
        "Offers can be changed only while the business is verified and managed.");

    /// <summary>J04 (ST-081 design §4.1): staff suspended the branch or its business.</summary>
    public static readonly Error SuspendedBusiness = Unprocessable(ErrorCodes.InvalidStateTransition,
        ProviderRefusals.Suspended);

    public static readonly Error DirectoryOnly = Unprocessable(CategoryDirectoryOnly,
        "This category lists providers only, with no offers.");

    public static readonly Error Restricted = Unprocessable(CategoryRestricted,
        "Offers in this category aren't taken yet.");

    public static readonly Error CategoryUnavailable = Unprocessable(CategoryNotAvailable,
        "This category isn't available for offers.");

    public static readonly Error PriceTypeRefused = Unprocessable(PriceTypeNotAllowed,
        "This price type isn't allowed for this category or kind of offer.");

    /// <summary>
    /// Design §8, §9.3; S-4: a SUSPENDED offer is moderation's: the provider can't edit, confirm, publish or remove it.
    /// </summary>
    public static readonly Error Suspended = Unprocessable(ErrorCodes.InvalidStateTransition,
        "This offer is suspended by moderation, so it can't be changed here.");

    /// <summary>Design §8: only a PUBLISHED offer can be paused (a PAUSED one answers as it is).</summary>
    public static readonly Error NotPausable = Unprocessable(ErrorCodes.InvalidStateTransition,
        "Only a published offer can be paused.");

    /// <summary>Design §8: publishing failed its checks, each named in <c>errors[]</c>.</summary>
    public static Error PublishBlocked(IReadOnlyList<FieldError> errors) =>
        new(ErrorCodes.InvalidStateTransition, "This offer can't be published yet.",
            StatusCodes.Status422UnprocessableEntity)
        { Errors = errors };

    public static Error OfferLimitReached(int limit) => Unprocessable(OfferLimitReachedCode,
        $"A branch can have at most {limit} offers.");

    public static Error ItemLimitReached(int limit) => Unprocessable(ItemLimitReachedCode,
        $"A business can have at most {limit} items of its own.");

    /// <summary>The fields that failed, each with its code (03 §4.2 <c>errors[]</c>).</summary>
    public static Error Invalid(IReadOnlyList<FieldError> errors) =>
        new(ErrorCodes.ValidationFailed, "Some fields are not valid.", StatusCodes.Status400BadRequest)
        {
            Errors = errors
        };

    /// <summary>409 on a field: the branch already has an active offer for the item, or one with the SKU.</summary>
    public static Error Conflict(string field, string message) =>
        new(ErrorCodes.Conflict, message, StatusCodes.Status409Conflict)
        {
            Errors = [new FieldError(field, ErrorCodes.Conflict, message)]
        };

    /// <summary>Copy (design §23.12, S-4): sources SUSPENDED or REMOVED, each named.</summary>
    public static Error SourcesNotCopyable(IReadOnlyList<FieldError> errors) =>
        new(ErrorCodes.InvalidStateTransition, "Suspended or removed offers can't be copied.",
            StatusCodes.Status422UnprocessableEntity)
        { Errors = errors };

    /// <summary>Copy (§23.12): sources a create would refuse today, each named with the rule it fails.</summary>
    public static Error CopiesRefused(IReadOnlyList<FieldError> errors) =>
        new(ErrorCodes.ValidationFailed, "Some offers can't be copied as they are.",
            StatusCodes.Status422UnprocessableEntity)
        { Errors = errors };

    /// <summary>Copy (§23.12): items the target branch already offers, each named.</summary>
    public static Error AlreadyOffered(IReadOnlyList<FieldError> errors) =>
        new(ErrorCodes.Conflict, "The branch already offers some of these items.", StatusCodes.Status409Conflict)
        { Errors = errors };

    private static Error Unprocessable(string code, string message) =>
        new(code, message, StatusCodes.Status422UnprocessableEntity);
}

/// <summary>The field codes of <c>errors[]</c> (design §4–§6, §23.5).</summary>
public static class FieldCodes
{
    public const string Required = "required";
    public const string Invalid = "invalid";
    public const string TooShort = "too_short";
    public const string TooLong = "too_long";
    public const string TooMany = "too_many";
    public const string OutOfRange = "out_of_range";
    public const string ContactDetailsNotAllowed = "contact_details_not_allowed";
    public const string LinkNotAllowed = "link_not_allowed";
    public const string NotAvailable = "not_available";
    public const string ReadOnly = "read_only";
    public const string OnlyOne = "only_one";
    public const string UnknownAttribute = "unknown_attribute";
    public const string IdentityAttribute = "identity_attribute";
    public const string NotIdentityAttribute = "not_identity_attribute";
    public const string KindNotAllowed = "kind_not_allowed";
    public const string RequiredForPriceType = "required_for_price_type";
    public const string PriceForbiddenForQuote = "price_forbidden_for_quote";
    public const string RangeRequiresStartingAt = "range_requires_starting_at";
    public const string RangeNotAboveAmount = "range_not_above_amount";
    public const string MrpBelowAmount = "mrp_below_amount";
    public const string MrpProductsOnly = "mrp_products_only";
    public const string MinHoursHourlyOnly = "min_hours_hourly_only";
    public const string UnitNotAllowed = "unit_not_allowed";
    public const string StockNotApplicableToService = "stock_not_applicable_to_service";
    public const string StockNotTracked = "stock_not_tracked";
    public const string BatchesNotAllowed = "batches_not_allowed";
    public const string NotARental = "not_a_rental";

    /// <summary>A room for women in a branch that shows its address (ST-114, DEC-091 item 4).</summary>
    public const string NeedsAreaOnly = "needs_area_only";

    // Copy (design §23.12).
    public const string SameBranch = "same_branch";
    public const string Duplicate = "duplicate";
    public const string SourceSuspended = "source_suspended";
    public const string SourceRemoved = "source_removed";
    public const string ItemNotAvailable = "item_not_available";
    public const string AlreadyOffered = "already_offered";
}
