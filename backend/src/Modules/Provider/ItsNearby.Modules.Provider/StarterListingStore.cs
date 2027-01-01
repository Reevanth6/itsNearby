using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Starter listings (ST-083, DEC-124): businesses taken from OpenStreetMap that nobody ever managed. One switch shows
/// or hides them all (<c>provider.starter_listing_switch</c>).
/// </summary>
public static class StarterListings
{
    /// <summary>
    /// The public rule for <c>provider.businesses business</c>, word for word as in <c>v_public_branches</c> (0093):
    /// whoever reads public businesses without that view asks this too. No row in the switch means off.
    /// </summary>
    public const string VisibleSql = """
        (business.source <> 'ADMIN_SEEDED' OR business.management_status <> 'NEVER_MANAGED'
               OR EXISTS (SELECT 1 FROM provider.starter_listing_switch WHERE is_shown))
        """;

    /// <summary>A starter listing, shown or not: nobody manages it, and nobody ever did.</summary>
    internal const string IsStarterSql =
        "(business.source = 'ADMIN_SEEDED' AND business.management_status = 'NEVER_MANAGED')";

    /// <summary>
    /// What no read may change, end or replace, as staff decide about it: a claim that is open, or a suspension
    /// (API-90.14).
    /// </summary>
    internal const string IsWithStaffSql = """
        (business.operational_status = 'SUSPENDED'
         OR EXISTS (SELECT 1 FROM provider.branches suspended
                    WHERE suspended.business_id = business.id AND suspended.status = 'SUSPENDED')
         OR EXISTS (SELECT 1 FROM provider.claims claim
                    WHERE claim.business_id = business.id AND claim.status = ANY(@openClaims)))
        """;
}

/// <summary>What a read of the map must know of our own data, read once at its start (ST-083 design §9.3).</summary>
public static class StarterListingStore
{
    private const int LookupSeconds = 300;

    /// <summary>Every place we have a row for, with its listing as it stands.</summary>
    public static async Task<IReadOnlyList<StarterRow>> RowsAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<PlaceRow>(new CommandDefinition($"""
            SELECT place.map_type AS mapType, place.map_id AS mapId, place.outcome, place.rule,
                   place.business_id AS businessId, place.corrected_fields AS correctedFields,
                   business.display_name AS name, business.display_name_kn AS nameKn,
                   business.primary_category_id AS categoryId, branch.public_address_text AS street,
                   ST_Y(branch.public_point::geometry) AS lat, ST_X(branch.public_point::geometry) AS lon,
                   branch.locality_id AS localityId,
                   business.id IS NOT NULL AND NOT {StarterListings.IsStarterSql} AS isClaimed,
                   {StarterListings.IsWithStaffSql} AS isWithStaff
            FROM provider.starter_places place
            LEFT JOIN provider.businesses business ON business.id = place.business_id
            LEFT JOIN LATERAL (
              SELECT listed.public_address_text, listed.public_point, listed.locality_id
              FROM provider.branches listed WHERE listed.business_id = business.id
              ORDER BY listed.created_at, listed.id LIMIT 1) branch ON true
            """, new { openClaims = ClaimStatuses.Open.ToArray() }, commandTimeout: LookupSeconds,
            cancellationToken: ct));
        return rows.Select(row => row.ToRow()).ToList();
    }

    /// <summary>
    /// The shops that joined, where they are and under which names: a place of theirs on the map is a double. Also one
    /// whose owner hid it, or took it off after it was public, or that staff suspended: the map must not bring it back.
    /// One that doesn't say where it is (SERVICE_AREA_ONLY) counts by its name in the whole city: a listing at the
    /// map's point would show what its owner hides (LOC-05). All of them are held for the length of one run, which an
    /// operator starts by hand: a few names and a point each (CS-42).
    /// </summary>
    public static async Task<StarterDoubles> JoinedShopsAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var shops = await connection.QueryAsync<JoinedShop>(new CommandDefinition($"""
            SELECT business.display_name AS name, business.display_name_kn AS nameKn, branch.name AS branchName,
                   ST_Y(branch.public_point::geometry) AS lat, ST_X(branch.public_point::geometry) AS lon
            FROM provider.branches branch
            JOIN provider.businesses business ON business.id = branch.business_id
            WHERE (branch.public_point IS NOT NULL OR branch.location_type = 'SERVICE_AREA_ONLY')
              AND (branch.status IN ('PUBLISHED', 'HIDDEN', 'SUSPENDED') OR branch.published_at IS NOT NULL)
              AND NOT {StarterListings.IsStarterSql}
            """, commandTimeout: LookupSeconds, cancellationToken: ct));
        var doubles = new StarterDoubles();
        foreach (var shop in shops)
            if (shop is { Lat: { } lat, Lon: { } lon })
                doubles.Add(StarterNames.KeysOf(shop.Name, shop.NameKn, shop.BranchName), lat, lon);
            else doubles.AddAnywhere(StarterNames.KeysOf(shop.Name, shop.NameKn));
        return doubles;
    }

    public static async Task<IReadOnlyCollection<StarterRemoval>> RemovalsAsync(NpgsqlConnection connection,
        CancellationToken ct) =>
        (await connection.QueryAsync<StarterRemovalRow>(new CommandDefinition("""
            SELECT key_version AS keyVersion, map_id_hash AS mapIdHash, name_place_hashes AS namePlaceHashes
            FROM provider.starter_removals
            """, cancellationToken: ct)))
        .Select(row => new StarterRemoval(row.KeyVersion, row.MapIdHash, row.NamePlaceHashes)).ToList();

    /// <summary>
    /// The locality of each point inside our region: the one whose boundary holds it, the nearest centre among
    /// several, else the nearest centre of all. A point outside the region has no entry (DB-02.3).
    /// </summary>
    public static async Task<IReadOnlyDictionary<MapPlaceId, Guid>> LocalitiesAsync(NpgsqlConnection connection,
        IReadOnlyList<(MapPlaceId Id, double Lat, double Lon)> points, CancellationToken ct)
    {
        var found = await connection.QueryAsync<(int Index, Guid LocalityId)>(new CommandDefinition("""
            WITH place AS (
              SELECT index::int AS index, ST_SetSRID(ST_MakePoint(lon, lat), 4326)::geography AS point
              FROM unnest(@lats, @lons) WITH ORDINALITY AS spot(lat, lon, index))
            SELECT place.index, coalesce(
              (SELECT holding.locality_id FROM taxonomy.v_public_localities holding
               WHERE ST_Covers(holding.boundary, place.point) ORDER BY holding.centroid <-> place.point LIMIT 1),
              (SELECT nearest.locality_id FROM taxonomy.v_public_localities nearest
               ORDER BY nearest.centroid <-> place.point LIMIT 1)) AS localityId
            FROM place
            JOIN taxonomy.v_public_service_regions region ON region.code = @region
            WHERE ST_Covers(region.boundary, place.point)
            """, new
        {
            lats = points.Select(point => point.Lat).ToArray(), lons = points.Select(point => point.Lon).ToArray(),
            region = ServiceRegions.Bengaluru
        }, commandTimeout: LookupSeconds, cancellationToken: ct));
        return found.ToDictionary(row => points[row.Index - 1].Id, row => row.LocalityId); // ordinality starts at 1
    }

    private sealed record JoinedShop(string Name, string? NameKn, string BranchName, double? Lat, double? Lon);

    // Properties, not constructors: Dapper reports an array column as System.Array, which matches no constructor.
    private sealed record StarterRemovalRow
    {
        public short KeyVersion { get; init; }
        public byte[] MapIdHash { get; init; } = [];
        public byte[][] NamePlaceHashes { get; init; } = [];
    }

    private sealed record PlaceRow
    {
        public string MapType { get; init; } = "";
        public long MapId { get; init; }
        public string Outcome { get; init; } = "";
        public string? Rule { get; init; }
        public Guid? BusinessId { get; init; }
        public string[] CorrectedFields { get; init; } = [];
        public string? Name { get; init; }
        public string? NameKn { get; init; }
        public Guid CategoryId { get; init; }
        public string? Street { get; init; }
        public double Lat { get; init; }
        public double Lon { get; init; }
        public Guid? LocalityId { get; init; }
        public bool IsClaimed { get; init; }
        public bool IsWithStaff { get; init; }

        public StarterRow ToRow() => new(new MapPlaceId(MapType, MapId), Outcome, Rule, BusinessId is { } businessId
            ? new StarterStanding(businessId, new StarterListing(Name!, NameKn, Street, CategoryId, Lat, Lon,
                StarterNames.KeysOf(Name, NameKn)), LocalityId, CorrectedFields.ToHashSet(StringComparer.Ordinal),
                IsClaimed, IsWithStaff)
            : null);
    }
}
