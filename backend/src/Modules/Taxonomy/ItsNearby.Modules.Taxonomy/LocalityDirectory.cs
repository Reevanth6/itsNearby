using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>Whether a point is in the service region, and the locality chosen for it there (else null).</summary>
public sealed record NearestLocality(bool IsInServiceRegion, LocalityItem? Locality);

/// <summary>
/// The Bengaluru locality gazetteer (LOC-01.5, ST-021): locality search (API-20.7), reverse geocoding (API-20.8,
/// LOC-01.6) and the area nearest an approximate point (LOC-01.7). Names come in English, or in Kannada where the
/// gazetteer has one (D013).
/// </summary>
public sealed class LocalityDirectory(IDbConnectionFactory database, TaxonomyOptions options)
{
    /// <summary>OD-02: the service region whose boundary decides LOC-01.6 and LOC-01.7.</summary>
    public const string ServiceRegionCode = "BLR";

    private const int MaxResults = 20;

    /// <summary>DEC-014: the broad kinds an approximate (IP-based) point is named by.</summary>
    private static readonly string[] BroadAreaKinds = ["SUBURB", "TOWN"];

    // DEC-014 order: an exact name or alias; then names that start with the query, the five priority
    // neighbourhoods (OD-02) and broader kinds first ("kora" is Koramangala before the village Koralur); then the
    // rest by closeness of spelling (a typo).
    private const string SearchSql = """
        SELECT l.id,
               CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
               ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon,
               CASE WHEN @lang = 'kn' AND area.name_kn IS NOT NULL THEN area.name_kn ELSE area.name_en END AS area
        FROM (
          -- IS TRUE: a missing Kannada name makes the comparison NULL, which would sort first.
          SELECT locality.*,
                 (lower(locality.name_en) = lower(@q) OR locality.name_kn = @q
                   OR EXISTS (SELECT 1 FROM unnest(locality.aliases) alias WHERE lower(alias) = lower(@q))) IS TRUE
                   AS is_exact,
                 (locality.name_en ILIKE @pattern || '%' OR locality.name_kn ILIKE @pattern || '%'
                   OR EXISTS (SELECT 1 FROM unnest(locality.aliases) alias WHERE alias ILIKE @pattern || '%')) IS TRUE
                   AS is_prefix,
                 similarity(locality.name_en, @q) AS spelling
          FROM taxonomy.localities locality) l
        LEFT JOIN taxonomy.localities area ON area.id = l.area_id
        WHERE l.is_prefix
           OR l.name_en ILIKE '%' || @pattern || '%'
           OR l.name_kn ILIKE '%' || @pattern || '%'
           OR EXISTS (SELECT 1 FROM unnest(l.aliases) alias WHERE alias ILIKE '%' || @pattern || '%')
           OR l.spelling >= @threshold
        ORDER BY l.is_exact DESC, l.is_prefix DESC,
                 CASE WHEN l.is_prefix THEN 0 ELSE l.spelling END DESC,
                 l.is_priority_neighborhood DESC,
                 array_position(ARRAY['SUBURB', 'TOWN', 'QUARTER', 'NEIGHBOURHOOD', 'LOCALITY', 'VILLAGE', 'HAMLET'],
                                l.kind),
                 l.spelling DESC, l.name_en, l.id
        LIMIT @limit
        """;

    // ADR-13: a locality whose polygon covers the point wins; the gazetteer has centroids only so far (DEC-014),
    // so in practice it is the nearest centroid. Outside the service region there is no locality (LOC-01.6).
    private const string NearestSql = """
        WITH origin AS (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS point)
        SELECT region.code IS NOT NULL AS isInServiceRegion, nearest.id, nearest.name, nearest.lat, nearest.lon,
               nearest.area
        FROM origin
        LEFT JOIN taxonomy.service_regions region
          ON region.code = @region AND ST_Covers(region.boundary, origin.point)
        LEFT JOIN LATERAL (
          SELECT l.id,
                 CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
                 ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon,
                 CASE WHEN @lang = 'kn' AND area.name_kn IS NOT NULL THEN area.name_kn ELSE area.name_en END AS area
          FROM taxonomy.localities l
          LEFT JOIN taxonomy.localities area ON area.id = l.area_id
          WHERE region.code IS NOT NULL AND (@kinds::text[] IS NULL OR l.kind = ANY (@kinds::text[]))
          ORDER BY l.boundary IS NOT NULL AND ST_Covers(l.boundary, origin.point) DESC,
                   l.centroid <-> origin.point
          LIMIT 1) nearest ON true
        """;

    /// <summary>Up to 20 localities matching <paramref name="query"/>; an empty query lists the first 20.</summary>
    public async Task<IReadOnlyList<LocalityItem>> SearchAsync(string query, string lang, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<LocalityRow>(new CommandDefinition(SearchSql,
            new
            {
                q = query,
                pattern = LikePatternOf(query),
                lang,
                limit = MaxResults,
                threshold = options.MisspellingThreshold
            },
            cancellationToken: ct));
        return rows.Select(row => row.ToItem()).ToList();
    }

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

    /// <summary>The query as an ILIKE pattern that matches it literally: "%" and "_" are not wildcards.</summary>
    private static string LikePatternOf(string query) =>
        query.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);

    private sealed record LocalityRow(Guid Id, string Name, double Lat, double Lon, string? Area)
    {
        public LocalityItem ToItem() => new(Id, Name, new Coordinates(Lat, Lon), Area);
    }

    /// <summary>The locality columns are all null when there is no locality (outside the region).</summary>
    private sealed record NearestRow(bool IsInServiceRegion, Guid? Id, string? Name, double? Lat, double? Lon,
        string? Area)
    {
        public LocalityItem? ToItem() =>
            Id is { } id ? new LocalityItem(id, Name!, new Coordinates(Lat!.Value, Lon!.Value), Area) : null;
    }
}
