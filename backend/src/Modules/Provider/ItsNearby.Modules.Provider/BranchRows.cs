using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A branch row as the provider APIs read it (API-40.6/40.7).</summary>
public sealed record BranchRow
{
    public Guid Id { get; init; }
    public Guid BusinessId { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string LocationType { get; init; }
    public required string Status { get; init; }
    public double? PublicLat { get; init; }
    public double? PublicLon { get; init; }
    public string? PublicAddressText { get; init; }
    public Guid? LocalityId { get; init; }
    public string? Pincode { get; init; }
    public string? LocationSource { get; init; }
    public int? LocationAccuracyM { get; init; }
    public DateTime? LocationConfirmedAt { get; init; }
    public string? LocationReviewReason { get; init; }
    public double? PendingLat { get; init; }
    public double? PendingLon { get; init; }
    public string? PendingAddressText { get; init; }
    public Guid? PendingLocalityId { get; init; }
    public string? PendingPincode { get; init; }
    public string? PendingLocationSource { get; init; }
    public string? ContactReviewReason { get; init; }
    public int Version { get; init; }

    public bool IsPublished => Status == BranchStatuses.Published;

    /// <summary>
    /// A draft has nothing public to protect: its flagged point is stored as its public one. Every other status keeps
    /// its public point while a flagged one waits (design §31, architect F1).
    /// </summary>
    public bool IsDraft => Status == BranchStatuses.Draft;

    /// <summary>A flagged point waits in the pending columns (design §31: the decisions act on this).</summary>
    public bool HasPendingLocation => PendingLat is not null;

    public BranchBeforePatch BeforePatch() =>
        new(Name, NameKn, LocationType, PublicAddressText, LocalityId, Pincode);

    public ProviderBranchDto ToDto(PrivateAddressDto? privateAddress, IReadOnlyList<ServiceAreaDto> serviceAreas,
        IReadOnlyList<BranchContactDto> contacts, BranchSchedule schedule) => new(Id, BusinessId, Name, NameKn,
        LocationType, Status, LocationOf(PublicLat, PublicLon, PublicAddressText), LocalityId, Pincode,
        LocationSource, LocationAccuracyM,
        LocationConfirmedAt is { } confirmed ? new DateTimeOffset(DateTime.SpecifyKind(confirmed, DateTimeKind.Utc))
            : null,
        LocationSource == LocationSources.GeocodedAddress,
        LocationReviewReason is { } reason ? new LocationReviewDto(reason, PendingOf()) : null,
        privateAddress, serviceAreas, contacts, schedule.RegularHours, schedule.SpecialHours, schedule.LiveStatus,
        schedule.LiveStatusTag, Version);

    private PendingLocationDto? PendingOf() => PendingLat is { } latitude && PendingLon is { } longitude
        ? new PendingLocationDto(latitude, longitude, PendingAddressText, PendingLocalityId, PendingPincode,
            PendingLocationSource)
        : null;

    private static LocationDto? LocationOf(double? lat, double? lon, string? addressText) =>
        lat is { } latitude && lon is { } longitude ? new LocationDto(latitude, longitude, addressText) : null;
}

/// <summary>The branch statuses this story reads (03 §2 <c>branches.status</c>).</summary>
public static class BranchStatuses
{
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string Hidden = "HIDDEN";
    public const string Suspended = "SUSPENDED";
    public const string Archived = "ARCHIVED";
}

/// <summary>The reads and writes of <c>provider.branches</c> for the provider APIs (ST-051 slice 1).</summary>
public static class BranchRows
{
    private const string SelectBranch = """
        SELECT branch.id, branch.business_id AS businessId, branch.name, branch.name_kn AS nameKn,
               branch.location_type AS locationType, branch.status,
               ST_Y(branch.public_point::geometry) AS publicLat, ST_X(branch.public_point::geometry) AS publicLon,
               branch.public_address_text AS publicAddressText, branch.locality_id AS localityId, branch.pincode,
               branch.location_source AS locationSource, branch.location_accuracy_m AS locationAccuracyM,
               branch.location_confirmed_at AS locationConfirmedAt,
               branch.location_review_reason AS locationReviewReason,
               ST_Y(branch.pending_public_point::geometry) AS pendingLat,
               ST_X(branch.pending_public_point::geometry) AS pendingLon,
               branch.pending_public_address_text AS pendingAddressText,
               branch.pending_locality_id AS pendingLocalityId, branch.pending_pincode AS pendingPincode,
               branch.pending_location_source AS pendingLocationSource,
               branch.contact_review_reason AS contactReviewReason, branch.version
        FROM provider.branches branch
        WHERE branch.id = @branchId AND branch.archived_at IS NULL
        """;

    /// <summary>The branch, unless archived; locked for a write when a transaction is given.</summary>
    public static Task<BranchRow?> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid branchId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<BranchRow>(new CommandDefinition(
            transaction is null ? SelectBranch : SelectBranch + " FOR NO KEY UPDATE OF branch",
            new { branchId }, transaction, cancellationToken: ct));

    /// <summary>PROV-04.2: the business's branches that count toward its limit; archived ones don't.</summary>
    public static Task<int> CountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid businessId,
        CancellationToken ct) =>
        connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*)::int FROM provider.branches WHERE business_id = @businessId AND archived_at IS NULL
            """, new { businessId }, transaction, cancellationToken: ct));

    /// <summary>
    /// A change to a branch's own rows (areas, contacts) moves the branch's version once (API-01.3): one UPDATE, which
    /// also sets the staff review reason when one is given. A reason already set stays until staff clear it, and so
    /// does the time it went up: a flag raised again keeps its place in the staff list (design §26.2, 0055). Returns
    /// the branch's new version; a branch that isn't there throws rather than answering version 0.
    /// </summary>
    public static Task<int> TouchAsync(BranchWrite write, string? contactReviewReason, CancellationToken ct) =>
        write.Connection.QuerySingleAsync<int>(new CommandDefinition("""
            UPDATE provider.branches
            SET updated_at = now(), contact_review_reason = coalesce(@reason::text, contact_review_reason),
                contact_review_since = CASE WHEN @reason::text IS NULL THEN contact_review_since
                                            ELSE coalesce(contact_review_since, now()) END
            WHERE id = @branchId
            RETURNING version
            """, new { reason = contactReviewReason, branchId = write.BranchId }, write.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// The locality a service-area provider's own point lies in (design §5): the one whose boundary holds it, else
    /// the nearest centre. Null when the point is outside the service region (DB-02.3).
    /// </summary>
    public static Task<Guid?> LocalityOfPrivatePointAsync(NpgsqlConnection connection, GeoPoint point,
        CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            WITH private_point AS (SELECT ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography AS point)
            SELECT locality.locality_id
            FROM private_point
            JOIN taxonomy.v_public_service_regions region
              ON region.code = @region AND ST_Covers(region.boundary, private_point.point)
            CROSS JOIN LATERAL (
              SELECT candidate.locality_id FROM taxonomy.v_public_localities candidate
              ORDER BY coalesce(ST_Covers(candidate.boundary, private_point.point), false) DESC,
                       candidate.centroid <-> private_point.point
              LIMIT 1) locality
            """, new { point.Lat, point.Lon, region = LocationChecks.ServiceRegion }, cancellationToken: ct));
}
