using System.Text.Json.Serialization;
using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-21.1 <c>PublicBranchDto</c>: an allowlist of named fields (ARC-02.5). Never a private address, a pincode,
/// who set a status, the legal name or a moderation reason (security review ST-040). A <c>SERVICE_AREA_ONLY</c>
/// branch has no <see cref="PublicLocation"/> and never a distance (LOC-05). Contacts are for a caller who passed
/// the default policy only (API-21.0, ADR-12, ST-041); <see cref="HasPhone"/> tells anyone whether there is a number
/// to sign in for, never which (BUG-035). <see cref="OffersPreview"/> holds up to 10 of the branch's
/// public offers, built by Catalog (ST-060 design §12); media stays empty until the media story.
/// </summary>
public sealed record PublicBranchDto(
    Guid Id,
    Guid BusinessId,
    string Slug,
    string Name,
    string? NameKn,
    string BusinessName,
    string? BusinessNameKn,
    string? Description,
    IReadOnlyList<PublicCategory> Categories,
    string LocationType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublicLocation? PublicLocation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublicServiceArea? ServiceArea,
    IReadOnlyList<PublicContact> Contacts,
    string ContactAccess,
    bool HasPhone,
    bool DirectionsAvailable,
    PublicHours Hours,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublicLiveStatus? LiveStatus,
    bool IsVerifiedProvider,
    DateTimeOffset? VerifiedAt,
    string ManagementStatus,
    string OperationalStatus,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StaleDataNotice? StaleDataNotice,
    RatingSummary RatingSummary,
    IReadOnlyList<object> Media,
    IReadOnlyList<OfferCard> OffersPreview,
    DateTimeOffset LastUpdatedAt)
{
    /// <summary>
    /// Its first category is a stay (ST-114): its offers are kinds of room, and an area-only one is where people live,
    /// not where it goes to work.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsStay { get; init; }

    /// <summary>
    /// The business has a website that staff approved (ST-121, DEC-107): anyone is told that there is one to sign in
    /// for, as <see cref="HasPhone"/>, never which. Always sent, as <see cref="HasPhone"/> is.
    /// </summary>
    public bool HasWebsite { get; init; }

    /// <summary>The approved website, with <see cref="Contacts"/> and for the same callers only (API-21.0).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Website { get; init; }
}

/// <summary>A public contact (API-21.1): <c>PHONE</c>, <c>WHATSAPP</c> or <c>EMAIL</c>.</summary>
public sealed record PublicContact(string Kind, string Value, bool IsPrimary);

/// <summary>A business category with its names (Taxonomy's contract); the primary category comes first.</summary>
public sealed record PublicCategory(Guid Id, string Name, string? NameKn);

/// <summary>
/// A storefront's public point and address: <c>STOREFRONT</c> and <c>HYBRID</c> branches only (LOC-05).
/// <see cref="IsApproximate"/>: the point came from a geocoded address, not the owner's GPS, so a distance to it is
/// shown as "~" (01 §4.4, ST-051 UX §12).
/// </summary>
public sealed record PublicLocation(double Lat, double Lon, string? AddressText, bool IsApproximate);

/// <summary>
/// Where a service-area provider works, generalized (LOC-05): locality names and a radius in whole km, never the
/// coverage polygon or its centre.
/// </summary>
public sealed record PublicServiceArea(
    string Summary,
    IReadOnlyList<string> LocalityNames,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ApproxRadiusKm);

/// <summary>Weekly and special hours, open now (null: hours not provided) and the next change (01 §4.6).</summary>
public sealed record PublicHours(
    IReadOnlyList<PublicWeeklyHours> Regular,
    IReadOnlyList<PublicSpecialHours> Special,
    bool? OpenNow,
    PublicHoursChange? NextChange);

/// <summary>A weekly row; times are "HH:mm" in Asia/Kolkata, "24:00" for the end of the day.</summary>
public sealed record PublicWeeklyHours(string ScheduleKind, int DayOfWeek, string OpensAt, string ClosesAt);

/// <summary>A holiday, closure or special opening from today up to a year ahead (01 §4.6).</summary>
public sealed record PublicSpecialHours(
    DateOnly DateFrom, DateOnly DateTo, string Kind, string? OpensAt, string? ClosesAt, string? Note);

public sealed record PublicHoursChange(DateTimeOffset At, bool IsOpenAfter);

/// <summary>
/// 01 §4.7: the last status the provider set. An expired one is still returned, never current, so the client can
/// say "Status not recently confirmed" (AC-PROV-06).
/// </summary>
public sealed record PublicLiveStatus(string Status, bool IsCurrent, DateTimeOffset SetAt, DateTimeOffset ExpiresAt);

/// <summary>D037: an unmanaged listing's facts may be out of date since this moment.</summary>
public sealed record StaleDataNotice(DateTimeOffset? Since);

/// <summary>Reviews arrive with ST-070; until then no rating.</summary>
public sealed record RatingSummary(double? Avg, int Count, IReadOnlyList<int> Histogram);

/// <summary>API-21.4: a public business and its public branches (at most 50, PROV-04.2), ordered by name.</summary>
public sealed record PublicBusinessDto(
    Guid Id,
    string Name,
    string? NameKn,
    IReadOnlyList<PublicCategory> Categories,
    IReadOnlyList<PublicBranchSummary> Branches,
    bool IsVerifiedProvider);

/// <summary>A branch in a business's list.</summary>
public sealed record PublicBranchSummary(
    Guid Id,
    string Name,
    string LocationType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LocalityName,
    bool? OpenNow);

/// <summary>API-21.0 <c>contactAccess</c> values.</summary>
public static class ContactAccess
{
    public const string SignInRequired = "SIGN_IN_REQUIRED";
    public const string Available = "AVAILABLE";
}
