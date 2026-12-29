namespace ItsNearby.Modules.Provider;

/// <summary>A public branch as <c>provider.v_public_branches</c> gives it (03 §3.15), with its point split.</summary>
public sealed record PublicBranchRow
{
    public Guid BranchId { get; init; }
    public Guid BusinessId { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string BusinessName { get; init; }
    public string? BusinessNameKn { get; init; }
    public string? Description { get; init; }
    public required string Slug { get; init; }
    public required string LocationType { get; init; }
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public string? PublicAddressText { get; init; }

    /// <summary>The point came from a geocoded address, not the owner's GPS (01 §4.4, ST-051 UX §12).</summary>
    public bool IsLocationApproximate { get; init; }

    public Guid? LocalityId { get; init; }
    public required string VerificationStatus { get; init; }
    public DateTime? VerifiedAt { get; init; }
    public required string OperationalStatus { get; init; }
    public required string ManagementStatus { get; init; }
    public DateTime? DataStaleSince { get; init; }

    /// <summary>The later of the branch's and its business's <c>updated_at</c>.</summary>
    public DateTime UpdatedAt { get; init; }

    /// <summary>The business's link that staff approved (ST-121), read for everyone: a guest is told that there is one.
    /// </summary>
    public string? Website { get; init; }
}

/// <summary>A public business (API-21.4): published, not archived, not suspended.</summary>
public sealed record PublicBusinessRow
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string VerificationStatus { get; init; }
    public required string OperationalStatus { get; init; }
}

/// <summary>A branch of a public business, for its branch list.</summary>
public sealed record BranchSummaryRow
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public required string LocationType { get; init; }
    public Guid? LocalityId { get; init; }
}

/// <summary>A <c>provider.business_categories</c> row.</summary>
public sealed record BusinessCategoryRow
{
    public Guid CategoryId { get; init; }
    public bool IsPrimary { get; init; }
}

/// <summary>
/// A <c>provider.branch_hours</c> row; the times are read as intervals into <see cref="TimeSpan"/>, which holds
/// 24:00 (TimeOnly can't).
/// </summary>
public sealed record WeeklyHoursRow
{
    public Guid BranchId { get; init; }
    public required string ScheduleKind { get; init; }
    public int DayOfWeek { get; init; }
    public TimeSpan OpensAt { get; init; }
    public TimeSpan ClosesAt { get; init; }
    public DateTime UpdatedAt { get; init; }

    public WeeklyInterval ToInterval() => new(ScheduleKind, DayOfWeek, OpensAt, ClosesAt);
}

/// <summary>A <c>provider.branch_special_hours</c> row.</summary>
public sealed record SpecialHoursRow
{
    public Guid BranchId { get; init; }
    public DateOnly DateFrom { get; init; }
    public DateOnly DateTo { get; init; }
    public required string Kind { get; init; }
    public TimeSpan? OpensAt { get; init; }
    public TimeSpan? ClosesAt { get; init; }
    public string? Note { get; init; }
    public DateTime UpdatedAt { get; init; }

    public SpecialDay ToSpecialDay() => new(DateFrom, DateTo, Kind, OpensAt, ClosesAt);
}

/// <summary>A <c>provider.branch_live_status</c> row, without <c>set_by</c> and <c>note</c> (not public).</summary>
public sealed record LiveStatusRow
{
    public Guid BranchId { get; init; }
    public required string Status { get; init; }
    public DateTime SetAt { get; init; }
    public DateTime ExpiresAt { get; init; }
}

/// <summary>A <c>provider.service_areas</c> row, without its coverage or generalized centre (LOC-05).</summary>
public sealed record ServiceAreaRow
{
    public required string Kind { get; init; }
    public int? RadiusM { get; init; }
    public Guid[]? LocalityIds { get; init; }
}

/// <summary>A public <c>provider.branch_contacts</c> row (API-21.0).</summary>
public sealed record ContactRow
{
    public required string Kind { get; init; }
    public required string Value { get; init; }
    public bool IsPrimary { get; init; }
}

/// <summary>
/// Everything the branch profile is built from, read in one round trip. <see cref="Contacts"/> is null for the guest
/// variant (API-21.0): the contacts weren't read. <see cref="HasPhone"/> is read for everyone: whether the branch has a
/// public phone, so a guest isn't asked to sign in for none (BUG-035). Any public phone, since the profile shows them
/// all; a search card counts the primary one alone, the only one it can call.
/// </summary>
public sealed record BranchProfileRows(
    PublicBranchRow Branch,
    IReadOnlyList<BusinessCategoryRow> Categories,
    IReadOnlyList<WeeklyHoursRow> WeeklyHours,
    IReadOnlyList<SpecialHoursRow> SpecialHours,
    LiveStatusRow? LiveStatus,
    IReadOnlyList<ServiceAreaRow> ServiceAreas,
    bool HasPhone,
    IReadOnlyList<ContactRow>? Contacts = null);

/// <summary>Everything the business profile is built from, read in one round trip.</summary>
public sealed record BusinessProfileRows(
    PublicBusinessRow Business,
    IReadOnlyList<BusinessCategoryRow> Categories,
    IReadOnlyList<BranchSummaryRow> Branches,
    IReadOnlyList<WeeklyHoursRow> WeeklyHours,
    IReadOnlyList<SpecialHoursRow> SpecialHours);
