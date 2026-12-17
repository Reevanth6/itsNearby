using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>An area clipped to Bengaluru, as WKB, with a radius's centre; ready to store.</summary>
public sealed record MeasuredArea(PlannedArea Plan, byte[] Coverage, byte[]? Center, bool IsTrimmed);

/// <summary>A locality named by a LOCALITIES area, and whether it has a mapped boundary (07 SQ-8).</summary>
public sealed record NamedLocality(Guid Id, string Name, bool HasBoundary);

/// <summary>
/// The coverage of service areas (design §15.2; DB-02.2, DB-02.3; security review ST-051 S-4). A radius is drawn
/// around a public point the server picks: a hybrid's shop, a service-area provider's locality centre. Every area is
/// clipped to the BLR region; polygons are simplified and measured in metres (UTM 43N, architect review §11).
/// Geometries travel as WKB, so nothing is rounded between the check and the write.
/// </summary>
public static class ServiceAreaWrites
{
    /// <summary>The point a branch's radius is drawn around: never the client's, never a private point.</summary>
    private const string Anchor = """
        anchor AS (
          SELECT CASE WHEN branch.location_type = 'HYBRID' THEN branch.public_point ELSE locality.centroid END AS point
          FROM provider.branches branch
          JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
          WHERE branch.id = @branchId)
        """;

    private const string Region = """
        region AS (SELECT boundary::geometry AS boundary FROM taxonomy.v_public_service_regions WHERE code = @region)
        """;

    /// <summary>
    /// Clips the <c>raw</c> CTE's shape to the region and reports what was cut (DB-02.3). A missing shape (a
    /// locality's boundary cleared after the request was checked) counts as outside, so it is refused, not stored:
    /// Dapper would read a NULL <c>isOutside</c> as false and send the NULL shape on to the insert.
    /// </summary>
    private const string ClipAndMeasure = $"""
        {Region},
        clipped AS (
          SELECT ST_Multi(ST_CollectionExtract(ST_Intersection(raw.shape, region.boundary), 3)) AS shape,
                 NOT ST_Covers(region.boundary, raw.shape) AS isTrimmed, raw.center
          FROM raw, region)
        SELECT ST_AsBinary(clipped.shape) AS coverage, ST_AsBinary(clipped.center) AS center,
               coalesce(ST_IsEmpty(clipped.shape), true) AS isOutside, clipped.isTrimmed,
               ST_Area(ST_Transform(clipped.shape, @srid)) / 1e6 AS areaKm2
        FROM clipped
        """;

    private const string RadiusShape = $"""
        WITH {Anchor},
        raw AS (SELECT ST_Buffer(anchor.point, @radiusMetres)::geometry AS shape, anchor.point::geometry AS center
                FROM anchor),
        {ClipAndMeasure}
        """;

    private const string LocalitiesShape = $"""
        WITH raw AS (
          SELECT ST_Union(locality.boundary::geometry) AS shape, NULL::geometry AS center
          FROM taxonomy.v_public_localities locality WHERE locality.locality_id = ANY(@localityIds)),
        {ClipAndMeasure}
        """;

    private const string PolygonShape = $"""
        WITH raw AS (
          SELECT ST_Transform(ST_SimplifyPreserveTopology(
                   ST_Transform(ST_SetSRID(ST_GeomFromGeoJSON(@geoJson), 4326), @srid), @simplifyMetres),
                 4326) AS shape,
                 NULL::geometry AS center),
        {ClipAndMeasure}
        """;

    /// <summary>The area clipped and measured, or why it can't be stored.</summary>
    public static async Task<Result<MeasuredArea>> MeasureAsync(BranchWrite write, BranchRow branch, PlannedArea area,
        ServiceAreaOptions options, CancellationToken ct)
    {
        if (area is PlannedPolygon polygon && !await IsValidAsync(write, polygon, ct))
            return Result<MeasuredArea>.Fail(ProviderErrors.Validation("polygon's rings cross or touch themselves."));
        var shape = await write.Connection.QuerySingleAsync<ShapeRow>(new CommandDefinition(ShapeSqlOf(area), new
        {
            branchId = write.BranchId,
            region = LocationChecks.ServiceRegion,
            srid = options.MetricSrid,
            radiusMetres = (area as PlannedRadius)?.RadiusMetres,
            localityIds = (area as PlannedLocalities)?.LocalityIds.ToArray(),
            geoJson = (area as PlannedPolygon)?.GeoJson,
            simplifyMetres = options.SimplifyMetres
        }, write.Transaction, cancellationToken: ct));
        if (shape.IsOutside) return Result<MeasuredArea>.Fail(ProviderErrors.CoverageOutsideServiceRegion);
        if (area is PlannedPolygon && branch.LocationType == LocationTypes.ServiceAreaOnly
            && shape.AreaKm2 < options.MinServiceAreaOnlyPolygonKm2)
            return Result<MeasuredArea>.Fail(ProviderErrors.ServiceAreaTooSmall(options.MinServiceAreaOnlyPolygonKm2));
        return Result<MeasuredArea>.Ok(new MeasuredArea(area, shape.Coverage!, shape.Center, shape.IsTrimmed));
    }

    /// <summary>The named localities that exist, with whether each has a mapped boundary.</summary>
    public static async Task<IReadOnlyList<NamedLocality>> LocalitiesAsync(NpgsqlConnection connection,
        IReadOnlyList<Guid> localityIds, CancellationToken ct) =>
        (await connection.QueryAsync<NamedLocality>(new CommandDefinition("""
            SELECT locality_id AS id, name_en AS name, boundary IS NOT NULL AS hasBoundary
            FROM taxonomy.v_public_localities WHERE locality_id = ANY(@localityIds)
            """, new { localityIds = localityIds.ToArray() }, cancellationToken: ct))).ToList();

    /// <summary>
    /// Replaces the branch's areas and touches the branch, so its version moves once (API-01.3). Returns the branch's
    /// new version.
    /// </summary>
    public static async Task<int> ReplaceAsync(BranchWrite write, IReadOnlyList<MeasuredArea> areas, IIdGenerator ids,
        CancellationToken ct)
    {
        await write.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.service_areas WHERE branch_id = @branchId", new { branchId = write.BranchId },
            write.Transaction, cancellationToken: ct));
        foreach (var area in areas)
            await write.Connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO provider.service_areas (id, branch_id, kind, center_generalized, radius_m, locality_ids,
                  coverage)
                VALUES (@id, @branchId, @kind, ST_GeomFromWKB(@center, 4326)::geography, @radiusMetres, @localityIds,
                  ST_GeomFromWKB(@coverage, 4326)::geography)
                """, new
            {
                id = ids.NewId(),
                branchId = write.BranchId,
                kind = area.Plan.Kind,
                center = area.Center,
                radiusMetres = (area.Plan as PlannedRadius)?.RadiusMetres,
                localityIds = (area.Plan as PlannedLocalities)?.LocalityIds.ToArray(),
                coverage = area.Coverage
            }, write.Transaction, cancellationToken: ct));
        return await BranchRows.TouchAsync(write, contactReviewReason: null, ct);
    }

    /// <summary>
    /// Design §15.2: a radius stays drawn around its anchor. Called by every branch patch, in its transaction, after
    /// the location is written; it changes nothing when the anchor didn't move, and returns the areas it moved. The
    /// clip can't come out empty: the patch refuses a point outside the region (DB-02.3) and every gazetteer locality
    /// lies inside it, so the buffer always holds its own anchor.
    /// </summary>
    public static Task<int> FollowAnchorAsync(BranchWrite write, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition($"""
            WITH {Anchor}, {Region}
            UPDATE provider.service_areas area
            SET center_generalized = anchor.point,
                coverage = ST_Multi(ST_CollectionExtract(
                  ST_Intersection(ST_Buffer(anchor.point, area.radius_m)::geometry, region.boundary), 3))::geography
            FROM anchor, region
            WHERE area.branch_id = @branchId AND area.kind = 'RADIUS'
              AND NOT ST_Equals(area.center_generalized::geometry, anchor.point::geometry)
            """, new { branchId = write.BranchId, region = LocationChecks.ServiceRegion }, write.Transaction,
            cancellationToken: ct));

    /// <summary>What the branch's areas cover together, in km² (overlaps counted once, as the public view).</summary>
    public static Task<double> AreaKm2Async(BranchWrite write, ServiceAreaOptions options, CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<double>(new CommandDefinition("""
            SELECT coalesce(ST_Area(ST_Transform(ST_Union(coverage::geometry), @srid)) / 1e6, 0)
            FROM provider.service_areas WHERE branch_id = @branchId
            """, new { branchId = write.BranchId, srid = options.MetricSrid }, write.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// The branch's areas as its owner reads them back, by kind: radius, localities, polygon (at most one of each).
    /// Not the order sent: one save's rows share <c>created_at</c> and UUIDv7 ids are ordered only to the ms.
    /// </summary>
    public static async Task<IReadOnlyList<ServiceAreaDto>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, BranchRow branch, CancellationToken ct) =>
        (await connection.QueryAsync<ServiceAreaRow>(new CommandDefinition("""
            SELECT kind, radius_m AS radiusM, locality_ids AS localityIds
            FROM provider.service_areas WHERE branch_id = @branchId
            ORDER BY array_position(ARRAY['RADIUS', 'LOCALITIES', 'POLYGON'], kind)
            """, new { branchId = branch.Id }, transaction, cancellationToken: ct)))
        .Select(row => new ServiceAreaDto(row.Kind, row.RadiusM / 1000.0, row.LocalityIds,
            row.Kind == ServiceAreaKinds.Radius ? branch.LocalityId : null))
        .ToList();

    private static string ShapeSqlOf(PlannedArea area) => area switch
    {
        PlannedRadius => RadiusShape,
        PlannedLocalities => LocalitiesShape,
        _ => PolygonShape
    };

    private static Task<bool> IsValidAsync(BranchWrite write, PlannedPolygon polygon, CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT ST_IsValid(ST_SetSRID(ST_GeomFromGeoJSON(@geoJson), 4326))", new { geoJson = polygon.GeoJson },
            write.Transaction, cancellationToken: ct));

    private sealed record ShapeRow
    {
        public byte[]? Coverage { get; init; }
        public byte[]? Center { get; init; }
        public bool IsOutside { get; init; }
        public bool IsTrimmed { get; init; }
        public double AreaKm2 { get; init; }
    }
}
