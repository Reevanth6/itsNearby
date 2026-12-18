namespace ItsNearby.Modules.Provider;

/// <summary>What both staff lists read of a flagged branch and its business (design §26.3).</summary>
public abstract record ReviewedBranchRow
{
    public Guid BranchId { get; init; }
    public required string BranchName { get; init; }
    public Guid BusinessId { get; init; }
    public required string BusinessName { get; init; }
    public required string Status { get; init; }
    public required string LocationType { get; init; }
    public int Version { get; init; }
    public required string Reason { get; init; }
    public DateTime FlaggedSince { get; init; }
    public int ChangesIn30Days { get; init; }

    public DateTimeOffset FlaggedSinceUtc => Utc(FlaggedSince);

    internal static DateTimeOffset Utc(DateTime time) => new(DateTime.SpecifyKind(time, DateTimeKind.Utc));
}

/// <summary>A branch whose location waits for staff, with its public and its proposed location.</summary>
public sealed record LocationReviewRow : ReviewedBranchRow
{
    public double? PublicLat { get; init; }
    public double? PublicLon { get; init; }
    public string? PublicAddressText { get; init; }
    public string? PublicLocalityName { get; init; }
    public string? PublicPincode { get; init; }
    public string? PublicSource { get; init; }
    public int? PublicAccuracyM { get; init; }
    public double? PendingLat { get; init; }
    public double? PendingLon { get; init; }
    public string? PendingAddressText { get; init; }
    public string? PendingLocalityName { get; init; }
    public string? PendingPincode { get; init; }
    public string? PendingSource { get; init; }
    public int? PendingAccuracyM { get; init; }
    public int? DistanceMetres { get; init; }

    /// <summary>
    /// A waiting point is compared with the public one; a draft's flagged point is its public one, and nothing public
    /// came before it (design §26.3).
    /// </summary>
    public LocationReviewItemDto ToDto(IReadOnlyList<LocationChangeDto> recentChanges)
    {
        var publicPoint = PointOf(PublicLat, PublicLon,
            new PointText(PublicAddressText, PublicLocalityName, PublicPincode, PublicSource, PublicAccuracyM));
        var pendingPoint = PointOf(PendingLat, PendingLon,
            new PointText(PendingAddressText, PendingLocalityName, PendingPincode, PendingSource, PendingAccuracyM));
        var isWaiting = pendingPoint is not null;
        return new LocationReviewItemDto(BranchId, BranchName, BusinessId, BusinessName, Status, LocationType,
            Version, Reason, FlaggedSinceUtc, isWaiting ? publicPoint : null, isWaiting ? pendingPoint : publicPoint,
            DistanceMetres, ChangesIn30Days, recentChanges);
    }

    private sealed record PointText(string? AddressText, string? LocalityName, string? Pincode, string? Source,
        int? AccuracyM);

    private static ReviewPointDto? PointOf(double? lat, double? lon, PointText text) =>
        lat is { } latitude && lon is { } longitude
            ? new ReviewPointDto(latitude, longitude, text.AddressText, text.LocalityName, text.Pincode, text.Source,
                text.AccuracyM)
            : null;
}

/// <summary>A branch flagged for its phone changes (DEC-050).</summary>
public sealed record ContactReviewRow : ReviewedBranchRow
{
    public ContactReviewItemDto ToDto(IReadOnlyList<string> phones, IReadOnlyList<ContactChangeDto> recentChanges) =>
        new(BranchId, BranchName, BusinessId, BusinessName, Status, LocationType, Version, Reason, FlaggedSinceUtc,
            phones, ChangesIn30Days, recentChanges);
}

/// <summary>One of a branch's location changes, with its author's id, which never leaves the server.</summary>
public sealed record LocationChangeRow(Guid BranchId, DateTime OccurredAt, string Source, int? MovedMetres,
    string? Reason, Guid? ActorUserId)
{
    public LocationChangeDto ToDto(string actorRole) =>
        new(ReviewedBranchRow.Utc(OccurredAt), Source, MovedMetres, Reason, actorRole);
}

/// <summary>
/// One of a branch's phone changes, with its author's id, which never leaves the server. Init properties, not a
/// positional record: Dapper reports a text[] column as System.Array and finds no constructor to match.
/// </summary>
public sealed record ContactChangeRow
{
    public Guid BranchId { get; init; }
    public DateTime OccurredAt { get; init; }
    public string[] PreviousPhones { get; init; } = [];
    public Guid? ActorUserId { get; init; }

    public ContactChangeDto ToDto(string actorRole) =>
        new(ReviewedBranchRow.Utc(OccurredAt), PreviousPhones, actorRole);
}
