using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-034, DEC-024, DEC-025: the places a search reads. Rings read through their location cells (migration 0025) find
/// what a ring holds and nothing less, the API names a ring's cells as the database does, and the box a query of only
/// a place stops at (migration 0026) holds everything within its radius (LOC-03.1). A search from the edge of the map
/// is answered (BUG-013).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchLocationCellTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Fact]
    public async Task Every_point_of_a_ring_is_in_its_cells_and_every_covering_area_in_the_origins_cell()
    {
        // A ring's cells must hold every storefront within its radius (spherical, as the search measures it),
        // whatever the direction: from Koramangala, from a cell corner and at a wider radius, up to the edge.
        var missedStorefronts = await QueryAsync<long>("""
            WITH origin AS (
              SELECT place, radius_meters, search.ring_cells(place, radius_meters) AS cells
              FROM (VALUES (77.6245, 12.9352, 5000.0), (77.6245, 12.9352, 10000.0),
                           (77.6953125, 12.9638671875, 5000.0), (77.6, 13.1, 20000.0)) AS ring(lon, lat, radius_meters)
              CROSS JOIN LATERAL (SELECT ST_SetSRID(ST_MakePoint(ring.lon, ring.lat), 4326)::geography AS place)
                AS centre),
            storefront AS (
              SELECT origin.cells, ST_Project(origin.place, origin.radius_meters * fraction, radians(bearing)) AS point,
                origin.place, origin.radius_meters
              FROM origin, generate_series(0, 359.5, 0.5) AS bearing, unnest('{0.5,0.995,0.9999,1.0,1.003}'::float8[])
                AS fraction)
            SELECT count(*) FILTER (WHERE NOT ('p' || ST_GeoHash(point::geometry, 5)) = ANY(cells))
            FROM storefront WHERE ST_Distance(point, place, false) <= radius_meters
            """);
        // A service area covering the origin touches the origin's cell among its kind's, which every ring includes.
        var missedAreas = await QueryAsync<long>("""
            WITH origin AS (SELECT ST_SetSRID(ST_MakePoint(77.6245, 12.9352), 4326)::geography AS place),
            area AS (
              SELECT kind, ST_Multi(shape)::geography AS coverage
              FROM origin,
                unnest('{OFFER,BRANCH}'::text[]) AS kind,
                LATERAL (VALUES (ST_Buffer(origin.place, 300)::geometry),
                                (ST_Buffer(origin.place, 25000)::geometry),
                                (ST_MakeEnvelope(77.62, 12.90, 77.63, 13.00, 4326))) AS shape(shape))
            SELECT count(*) FILTER (WHERE NOT search.covering_cell(origin.place, area.kind)
                                              = ANY(search.location_cells(area.kind, NULL, area.coverage))
                                       OR NOT search.covering_cell(origin.place, area.kind)
                                              = ANY(search.ring_cells(origin.place, 5000)))
            FROM origin, area
            """);

        Assert.Equal([0L], missedStorefronts);
        Assert.Equal([0L], missedAreas);
    }

    [Fact]
    public async Task The_api_names_a_rings_cells_as_the_database_does()
    {
        // DEC-025: the API sends the cells, and migration 0025's functions name the documents' own. One cell too few
        // loses storefronts; one too many reads documents that the radius then drops. The origins are just under two
        // cells apart, so each lies elsewhere in its cell; the last is the corner of four cells.
        var rings = await QueryAsync<(double Lat, double Lon, double RadiusMeters, string[] Cells)>("""
            SELECT lat, lon, radius_meters AS radiusMeters,
              search.ring_cells(ST_SetSRID(ST_MakePoint(lon, lat), 4326)::geography, radius_meters) AS cells
            FROM (SELECT lat::float8 AS lat, lon::float8 AS lon
                  FROM generate_series(12.6, 13.4, 0.0791) AS lat, generate_series(77.2, 78.0, 0.0873) AS lon
                  UNION ALL VALUES (12.9638671875, 77.6953125)) AS origin,
              unnest('{1000,2000,5000,10000,20000,50000}'::float8[]) AS radius_meters
            """);

        Assert.NotEmpty(rings);
        Assert.All(rings,
            ring => Assert.Equal(ring.Cells, LocationCells.OfRing(ring.Lat, ring.Lon, ring.RadiusMeters)));
    }

    [Fact]
    public async Task Every_point_within_a_radius_is_in_its_reach_box()
    {
        // A place query's nearest-first reads end at this box (migration 0026), so it must hold every storefront
        // within the radius (spherical, as the search measures it), in every direction, up to the edge.
        var missedStorefronts = await QueryAsync<long>("""
            WITH origin AS (
              SELECT ST_SetSRID(ST_MakePoint(ring.lon, ring.lat), 4326)::geography AS place, ring.radius_meters
              FROM (VALUES (77.6245, 12.9352, 5000.0), (77.6245, 12.9352, 50000.0), (77.6, 13.1, 20000.0))
                AS ring(lon, lat, radius_meters)),
            storefront AS (
              SELECT origin.place, origin.radius_meters,
                ST_Project(origin.place, origin.radius_meters * fraction, radians(bearing)) AS point
              FROM origin, generate_series(0, 359.5, 0.5) AS bearing, unnest('{0.5,0.995,0.9999,1.0}'::float8[])
                AS fraction)
            SELECT count(*) FILTER (WHERE NOT point && search.reach_box(place, radius_meters))
            FROM storefront WHERE ST_Distance(point, place, false) <= radius_meters
            """);

        Assert.Equal([0L], missedStorefronts);
    }

    [Fact]
    public async Task A_ring_finds_the_storefronts_at_its_edge_in_every_direction()
    {
        // LOC-03.1: 4.9 km away in eight directions, across several cells, all within the first ring.
        var offers = Enumerable.Range(0, 8)
            .Select(octant => OfferAt(0) with { PublicPoint = Towards(octant * 45, 4.9) }).ToList();
        await SeedAsync(offers);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan"));

        Assert.Equal(5, response.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal(offers.Select(offer => offer.Id).Order(), IdsOf(response).Order());
    }

    [Theory]
    [InlineData("12.97", "179.99")]
    [InlineData("12.97", "-180")]
    [InlineData("89.99", "77.59")]
    [InlineData("-90", "0")]
    public async Task A_search_from_the_edge_of_the_map_is_answered(string lat, string lon)
    {
        // BUG-013: LOC-01.6 allows an origin anywhere, and from here some of a ring's cells would lie past the 180°
        // line or a pole, where there are none to name.
        await SeedAsync([OfferAt(1)]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), $"/v1/search?q=ceiling%20fan&lat={lat}&lon={lon}");

        Assert.Empty(ResultsOf(response));
        Assert.Contains("OUTSIDE_COVERAGE", response.GetProperty("notices").EnumerateArray()
            .Select(notice => notice.GetString()));
    }

    [Fact]
    public async Task A_storefront_that_moves_is_found_where_it_now_is()
    {
        // The cells are generated from the place (migration 0025): an indexer update that moves the storefront
        // moves them too.
        var offer = OfferAt(30);
        await SeedAsync([offer]);
        await using var api = Api();
        var client = api.CreateClient();
        var beforeMove = await SearchAsync(client, Near("ceiling fan", "&radiusKm=5"));

        var near = East(2);
        await ExecuteAsync("""
            UPDATE search.search_documents
            SET public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography WHERE id = @id
            """, new { lon = near.Lon, lat = near.Lat, id = offer.Id });
        var afterMove = await SearchAsync(client, Near("ceiling fan", "&radiusKm=5"));

        Assert.Empty(ResultsOf(beforeMove));
        Assert.Equal([offer.Id], IdsOf(afterMove));
    }

    [Fact]
    public async Task With_every_ring_read_through_cells_a_sparse_search_still_reaches_the_widest()
    {
        // DEC-024's CellBoundMaxKm reaching the whole ladder: no ring is enough, so the last one is searched.
        await SeedAsync([OfferAt(3), OfferAt(30)]);
        await using var api = Api(("Search:Expansion:CellBoundMaxKm", "50"));

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan"));

        Assert.Equal((50, 2), (response.GetProperty("location").GetProperty("radiusKm").GetInt32(),
            ResultsOf(response).Count));
    }
}
