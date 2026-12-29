using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>Whether a point is in the service region, and the locality chosen for it there (else null).</summary>
public sealed record NearestLocality(bool IsInServiceRegion, LocalityItem? Locality);

/// <summary>
/// Points on the Bengaluru locality gazetteer (LOC-01.5, ST-021), with PostGIS: reverse geocoding (API-20.8,
/// LOC-01.6) and the area nearest an approximate point (LOC-01.7). Names come in English, or in Kannada where the
/// gazetteer has one (D013). Locality search by name is in memory (<see cref="LocalityIndex"/>, ST-024).
/// </summary>
public sealed class LocalityDirectory(IDbConnectionFactory database)
{
    /// <summary>OD-02: the service region whose boundary decides LOC-01.6 and LOC-01.7.</summary>
    public const string ServiceRegionCode = ServiceRegions.Bengaluru;

    /// <summary>
    /// A served area farther away than the widest search reaches is no help to name (ST-119 slice 5): Mysuru's nearest
    /// is 109 km away.
    /// </summary>
    private const int ServedAreaWithinMeters = 50_000;

    /// <summary>
    /// DEC-014: the broad kinds an approximate (IP-based) point is named by, and a point outside the region is led to:
    /// the nearest place of any kind to Hosur is a hamlet.
    /// </summary>
    private static readonly string[] BroadAreaKinds = ["SUBURB", "TOWN"];

    // ADR-13: a locality whose polygon covers the point wins; the gazetteer has centroids only so far (DEC-014),
    // so in practice it is the nearest centroid. Outside the service region there is no locality (LOC-01.6).
    // Two steps, so each uses its GiST index: the polygon check (gx_localities_boundary), then the
    // nearest-neighbour search (gx_localities_centroid). Sorting by both at once read every row.
    private const string NearestSql = """
        WITH origin AS (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS point),
        region AS (
          SELECT EXISTS (SELECT 1 FROM taxonomy.service_regions service_region
                         WHERE service_region.code = @region
                           AND ST_Covers(service_region.boundary, (SELECT point FROM origin))) AS is_in_region),
        chosen AS (
          SELECT COALESCE(
                   (SELECT l.id FROM taxonomy.localities l
                    WHERE ST_Covers(l.boundary, (SELECT point FROM origin))
                      AND (@kinds::text[] IS NULL OR l.kind = ANY (@kinds::text[]))
                    ORDER BY l.centroid <-> (SELECT point FROM origin) LIMIT 1),
                   (SELECT l.id FROM taxonomy.localities l
                    WHERE @kinds::text[] IS NULL OR l.kind = ANY (@kinds::text[])
                    ORDER BY l.centroid <-> (SELECT point FROM origin) LIMIT 1)) AS id
          FROM region
          WHERE region.is_in_region)
        SELECT region.is_in_region AS isInServiceRegion, l.id,
               CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
               ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon, l.slug::text AS slug,
               CASE WHEN @lang = 'kn' AND area.name_kn IS NOT NULL THEN area.name_kn ELSE area.name_en END AS area
        FROM region
        LEFT JOIN chosen ON true
        LEFT JOIN taxonomy.localities l ON l.id = chosen.id
        LEFT JOIN taxonomy.localities area ON area.id = l.area_id
        """;

    /// <summary>
    /// API-20.8: the locality <paramref name="point"/> is in, or nearest to; with <paramref name="isBroadAreaOnly"/>,
    /// the nearest suburb or town (LOC-01.7).
    /// </summary>
    public async Task<NearestLocality> FindNearestAsync(Coordinates point, string lang, bool isBroadAreaOnly,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await connection.QuerySingleAsync<NearestRow>(new CommandDefinition(NearestSql,
            new
            {
                lat = point.Lat,
                lon = point.Lon,
                lang,
                region = ServiceRegionCode,
                kinds = isBroadAreaOnly ? BroadAreaKinds : null
            },
            cancellationToken: ct));
        return new NearestLocality(row.IsInServiceRegion, row.ToItem());
    }

    // Inside the region only: the gazetteer may hold a place beyond its boundary, which isn't served.
    private const string NearestServedSql = """
        WITH origin AS (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS point)
        SELECT l.id, CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
               ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon, l.slug::text AS slug,
               ST_Distance(l.centroid, (SELECT point FROM origin)) AS distanceMeters
        FROM taxonomy.localities l
        WHERE l.kind = ANY (@kinds::text[])
          AND ST_DWithin(l.centroid, (SELECT point FROM origin), @withinMeters)
          AND EXISTS (SELECT 1 FROM taxonomy.service_regions service_region
                      WHERE service_region.code = @region AND ST_Covers(service_region.boundary, l.centroid))
        ORDER BY l.centroid <-> (SELECT point FROM origin)
        LIMIT 1
        """;

    /// <summary>
    /// LOC-01.6: the suburb or town of the service region nearest to <paramref name="point"/>, a point outside it; null
    /// when none is within the widest search.
    /// </summary>
    public async Task<NearestServedArea?> FindNearestServedAreaAsync(Coordinates point, string lang,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ServedAreaRow>(new CommandDefinition(NearestServedSql,
            new
            {
                lat = point.Lat,
                lon = point.Lon,
                lang,
                region = ServiceRegionCode,
                kinds = BroadAreaKinds,
                withinMeters = ServedAreaWithinMeters
            },
            cancellationToken: ct));
        return row?.ToArea();
    }

    private sealed record ServedAreaRow(Guid Id, string Name, double Lat, double Lon, string Slug,
        double DistanceMeters)
    {
        /// <summary>A suburb or town has no area of its own (DEC-014). "About 0 km" would say nothing.</summary>
        public NearestServedArea ToArea() =>
            new(new LocalityItem(Id, Name, new Coordinates(Lat, Lon), Area: null, Slug),
                Math.Max(1, (int)Math.Round(DistanceMeters / 1000)));
    }

    /// <summary>
    /// The locality columns are all null when there is no locality (outside the region), and all set when there is
    /// one: they are NOT NULL in <c>taxonomy.localities</c> (the slug since 0043), so the <c>!</c>s hold.
    /// </summary>
    private sealed record NearestRow(bool IsInServiceRegion, Guid? Id, string? Name, double? Lat, double? Lon,
        string? Slug, string? Area)
    {
        public LocalityItem? ToItem() =>
            Id is { } id ? new LocalityItem(id, Name!, new Coordinates(Lat!.Value, Lon!.Value), Area, Slug!) : null;
    }
}
