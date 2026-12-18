using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.14's body: a reason code from <see cref="BranchReasons"/> (DEC-051).</summary>
public sealed record BranchReasonRequest(string? Reason);

/// <summary>
/// API-40.13 and API-40.14's answer: the branch as its owner reads it, and what publishing it didn't require but the
/// owner should still do (<c>hours_missing</c>), as 03 §4.2's items.
/// </summary>
public sealed record BranchPublicationDto(ProviderBranchDto Branch, IReadOnlyList<FieldError> Warnings);

/// <summary>
/// A publication change: who, which branch, the version they read, and the reason code if one is taken.
/// </summary>
public sealed record BranchStatusChange(BranchVersionedWrite Write, string? Reason);

/// <summary>
/// DEC-051: the reasons an owner gives for hiding or archiving a branch. Codes only, so the audit holds no text.
/// </summary>
public static class BranchReasons
{
    public static readonly IReadOnlySet<string> Unpublish = new HashSet<string>(StringComparer.Ordinal)
    {
        "TEMPORARILY_CLOSED", "UPDATING_DETAILS", "OTHER"
    };

    public static readonly IReadOnlySet<string> Archive = new HashSet<string>(StringComparer.Ordinal)
    {
        "CLOSED_PERMANENTLY", "MOVED", "DUPLICATE", "OTHER"
    };

    /// <summary>The reason, if it is one of <paramref name="allowed"/>; else a 400 naming them.</summary>
    public static Result<string> Check(string? reason, IReadOnlySet<string> allowed) =>
        reason is not null && allowed.Contains(reason)
            ? Result<string>.Ok(reason)
            : Result<string>.Fail(ProviderErrors.Validation(
                $"reason must be one of {string.Join(", ", allowed.Order(StringComparer.Ordinal))}."));
}

/// <summary>What the publish check reads, under the business and branch locks (design §16.2).</summary>
public sealed record PublishFacts
{
    public required string VerificationStatus { get; init; }
    public required string PublicationStatus { get; init; }
    public required string OperationalStatus { get; init; }
    public required string BranchStatus { get; init; }
    public required string LocationType { get; init; }
    public bool HasPublicPoint { get; init; }
    public bool IsLocationUnderReview { get; init; }
    public int PublicPhones { get; init; }
    public int ServiceAreas { get; init; }
    public int HoursRows { get; init; }
}

/// <summary>
/// How <see cref="PublishFacts"/> are read, once for both readers: API-40.13 under its locks, and the branch list
/// (API-40.6b, ST-053 design §14, architect F11) for every listed branch in the same statement, so the list's
/// <c>publishBlockers</c> are the checklist's own codes.
/// </summary>
internal static class PublishFactsSql
{
    /// <summary>
    /// The <see cref="PublishFacts"/> columns, over <c>branch</c> and its <c>business</c>. API-40.6b's list splits its
    /// rows on the first, <c>verificationStatus</c>: keep it first.
    /// </summary>
    public const string Columns = """
        business.verification_status AS verificationStatus,
               business.publication_status AS publicationStatus,
               business.operational_status AS operationalStatus,
               branch.status AS branchStatus, branch.location_type AS locationType,
               branch.public_point IS NOT NULL AS hasPublicPoint,
               branch.location_review_reason IS NOT NULL AS isLocationUnderReview,
               (SELECT count(*)::int FROM provider.branch_contacts contact
                WHERE contact.branch_id = branch.id AND contact.kind = 'PHONE' AND contact.is_public)
                 AS publicPhones,
               (SELECT count(*)::int FROM provider.service_areas area
                WHERE area.branch_id = branch.id) AS serviceAreas,
               (SELECT count(*)::int FROM provider.branch_hours hours
                WHERE hours.branch_id = branch.id) AS hoursRows
        """;

    public const string BranchAndBusiness = """
        FROM provider.branches branch
        JOIN provider.businesses business ON business.id = branch.business_id
        """;
}

/// <summary>
/// API-40.13's checklist (design §16.2, DEC-051): every check that fails, so the owner fixes them all at once. A phone
/// change waiting for staff doesn't block publishing (01 §4.5: it takes effect at once); a location under review does.
/// </summary>
public static class PublishCheck
{
    public static IReadOnlyList<FieldError> ErrorsOf(PublishFacts facts)
    {
        var errors = new List<FieldError>();
        if (facts.VerificationStatus != VerificationStatuses.Verified)
            errors.Add(new FieldError("business", "business_not_verified",
                "The business must be verified before its branches are published."));
        if (facts.PublicationStatus is not (BusinessPublication.Draft or BusinessPublication.Published)
            || facts.OperationalStatus == BusinessPublication.Suspended)
            errors.Add(new FieldError("business", "business_not_publishable",
                "The business is hidden or suspended, so its branches can't be published."));
        if (facts.BranchStatus == BranchStatuses.Suspended)
            errors.Add(new FieldError("status", "branch_not_publishable",
                "The branch is suspended; only staff can lift a suspension."));
        if (facts.PublicPhones == 0)
            errors.Add(new FieldError("contacts", "public_phone_missing", "Add a phone number customers can call."));
        AddLocationErrors(facts, errors);
        return errors;
    }

    public static IReadOnlyList<FieldError> WarningsOf(PublishFacts facts) => facts.HoursRows == 0
        ? [new FieldError("hours", "hours_missing", "Add opening hours so customers know when to come.")]
        : [];

    private static void AddLocationErrors(PublishFacts facts, List<FieldError> errors)
    {
        var hasShop = facts.LocationType != LocationTypes.ServiceAreaOnly;
        var hasAreas = facts.LocationType != LocationTypes.Storefront;
        if (hasShop && !facts.HasPublicPoint)
            errors.Add(new FieldError("publicLocation", "public_location_missing", "Set the shop's location."));
        if (hasAreas && facts.ServiceAreas == 0)
            errors.Add(new FieldError("serviceAreas", "service_area_missing", "Set the areas you serve."));
        if (facts.IsLocationUnderReview)
            errors.Add(new FieldError("publicLocation", "location_under_review",
                "The location is waiting for a check by our team; the branch can be published after it."));
    }
}

/// <summary>The business values the publish check reads (03 §2 <c>businesses</c>).</summary>
public static class BusinessPublication
{
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string Suspended = "SUSPENDED";
}
