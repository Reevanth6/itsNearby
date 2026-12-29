using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Reads public branches from Provider's <c>v_public_branches</c> (ARC-02.3) for search documents: the BRANCH
/// document's facts, and the place every OFFER document of the branch shares (ST-060 design §13.2). The service area
/// is generalised and clipped here, once per branch however many offers it has, by one rule for both kinds (07 SD-3,
/// LOC-05.1). Reads in the indexing transaction and keeps nothing, so safe as a singleton.
/// </summary>
public sealed class BranchPlaces(SearchCoverageOptions coverage)
{
    /// <summary>03 §3.2 <c>businesses.verification_status</c> of an ownership-verified provider.</summary>
    private const string Verified = "VERIFIED";

    /// <summary>
    /// 07 SD-3: the union of the branch's areas, simplified in metres, back in degrees, then clipped to the region
    /// (simplifying can move an edge outward, so it comes first). An empty result is no coverage. The region is
    /// joined, not inner-joined: a missing one must fail the load, not empty it (architect review §20).
    /// </summary>
    private const string ReadSql = """
        SELECT branch.branch_id AS id, branch.business_id AS businessId, branch.category_ids AS categoryIds,
               branch.location_type AS locationType,
               ST_Y(branch.public_point::geometry) AS lat, ST_X(branch.public_point::geometry) AS lon,
               CASE WHEN NOT ST_IsEmpty(generalised.shape) THEN ST_AsGeoJSON(generalised.shape) END
                 AS coverageGeoJson,
               branch.name, branch.name_kn AS nameKn, branch.business_name AS businessName,
               branch.business_name_kn AS businessNameKn, branch.description,
               branch.verification_status = @verified AS isVerified, branch.management_status AS managementStatus,
               branch.operational_status AS operationalStatus, branch.has_hours AS hasHours,
               branch.is_location_approximate AS isLocationApproximate,
               branch.branch_version::bigint + branch.business_version AS sourceVersion,
               region.boundary IS NULL AS isRegionMissing
        FROM provider.v_public_branches branch
        LEFT JOIN taxonomy.v_public_service_regions region ON region.code = @region
        CROSS JOIN LATERAL (SELECT ST_Multi(ST_CollectionExtract(ST_Intersection(
            ST_Transform(ST_SimplifyPreserveTopology(ST_Transform(branch.coverage::geometry, @metricSrid),
              @simplifyMetres), 4326),
            region.boundary::geometry), 3)) AS shape) AS generalised
        WHERE branch.branch_id = ANY(@ids)
        """;

    /// <summary>The public ones of these branches; a branch the view doesn't list is left out.</summary>
    /// <exception cref="InvalidOperationException">The search region has no boundary to clip to.</exception>
    public async Task<IReadOnlyList<BranchDocumentRow>> ReadAsync(IReadOnlyCollection<Guid> branchIds,
        IndexingTransaction transaction, CancellationToken ct)
    {
        var rows = (await transaction.Connection.QueryAsync<BranchDocumentRow>(new CommandDefinition(ReadSql, new
        {
            ids = branchIds.ToArray(),
            region = ServiceRegions.Bengaluru,
            verified = Verified,
            metricSrid = coverage.MetricSrid,
            simplifyMetres = coverage.SimplifyMetres
        }, transaction.Transaction, cancellationToken: ct))).ToList();
        if (rows.Any(row => row.IsRegionMissing))
            throw new InvalidOperationException(
                $"The search region {ServiceRegions.Bengaluru} has no boundary, so no coverage can be clipped to it.");
        return rows;
    }
}

/// <summary>
/// A public branch as <see cref="BranchPlaces"/> reads it. <see cref="SourceVersion"/> is the branch's and the
/// business's versions added: each only grows, so the sum grows with every change to either (ST-051 design §17.2).
/// </summary>
public sealed record BranchDocumentRow
{
    public Guid Id { get; init; }
    public Guid BusinessId { get; init; }
    public required Guid[] CategoryIds { get; init; }
    public required string LocationType { get; init; }
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public string? CoverageGeoJson { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string BusinessName { get; init; }
    public string? BusinessNameKn { get; init; }
    public string? Description { get; init; }
    public bool IsVerified { get; init; }
    public required string ManagementStatus { get; init; }
    public required string OperationalStatus { get; init; }
    public bool HasHours { get; init; }
    public bool IsLocationApproximate { get; init; }
    public long SourceVersion { get; init; }
    public bool IsRegionMissing { get; init; }
}
