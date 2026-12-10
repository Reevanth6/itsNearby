using System.Globalization;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-034, DEC-024, DEC-025: the search SQL tuned for 5 lakh documents. Rings read through their location cells
/// (migration 0025) find what a ring holds and nothing less; a query of only a place reads nearest first up to the
/// radius (migration 0026) and cuts as before; a text or category match skips the scores that can't beat it without
/// changing any score (07 SR-2, LOC-03.1, 07 §4.5); the planner keeps few titles (migration 0027).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchLocationCellTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private const double KilometresPerDegreeLatitude = 111.195;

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

    [Fact]
    public async Task A_place_query_cuts_offers_first_nearest_first_with_covering_areas_at_0_km()
    {
        // 07 SR-2 step 3 for a query of only a place: of 3 candidates, the offer whose area covers Whitefield
        // (its storefront 30 km away) and the two nearest; the farther offer and the branch are cut.
        var whitefield = await WhitefieldCentreAsync();
        var nearest = new[] { 1, 2, 4 }
            .Select(kilometres => OfferAt(0) with { PublicPoint = East(kilometres, whitefield) }).ToList();
        var covering = OfferAt(0) with
        {
            LocationType = "HYBRID",
            PublicPoint = East(30, whitefield),
            CoverageGeoJson = SquareAround(whitefield, 8)
        };
        var branch = BranchAt(0, "Whitefield Fans", Fans) with { PublicPoint = East(0.5, whitefield) };
        await SeedAsync([.. nearest, covering], [branch]);
        await using var api = Api(CandidateLimitOf(3));

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(new[] { covering.Id, nearest[0].Id, nearest[1].Id }.Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task Branches_fill_what_the_offers_leave_of_a_place_querys_cut()
    {
        var whitefield = await WhitefieldCentreAsync();
        var offer = OfferAt(0) with { PublicPoint = East(3, whitefield) };
        var branches = new[] { 1, 2, 4 }
            .Select(kilometres =>
                BranchAt(0, "Whitefield Fans", Fans) with { PublicPoint = East(kilometres, whitefield) })
            .ToList();
        var coveringPro = BranchAt(0, "Fan Repairs Whitefield", Fans) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(whitefield, 4)
        };
        await SeedAsync([offer], [.. branches, coveringPro]);
        await using var api = Api(CandidateLimitOf(3));

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(new[] { offer.Id, coveringPro.BranchId, branches[0].BranchId }.Order(),
            IdsOf(response).Order());
    }

    [Theory]
    [InlineData("", "offer,branch")]
    [InlineData("&resultKinds=EXACT_OFFER", "offer")]
    [InlineData("&resultKinds=PROVIDER", "branch")]
    public async Task A_place_query_finds_each_covering_service_area_once_under_its_own_kind(string filters,
        string expectedNames)
    {
        // Without a kind filter only the cell's prefix (migration 0025) tells the covering offers from the covering
        // branches: a shared prefix would return each twice, and swapped ones nothing under a kind filter (01 §3.5).
        var whitefield = await WhitefieldCentreAsync();
        var documents = new Dictionary<string, SearchDocumentFacts>
        {
            ["offer"] = ServiceAreaOf(OfferAt(0, "Fan fitting")),
            ["branch"] = ServiceAreaOf(BranchAt(0, "Fan Repairs Whitefield", Fans))
        };
        await SeedAsync([documents["offer"]], [documents["branch"]]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield", filters));

        Assert.Equal(expectedNames.Split(',').Select(name => documents[name].Id).Order(), IdsOf(response).Order());

        SearchDocumentFacts ServiceAreaOf(SearchDocumentFacts facts) => facts with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(whitefield, 4)
        };
    }

    [Fact]
    public async Task A_place_query_finds_the_storefronts_at_its_radius_in_every_direction()
    {
        // LOC-03.1 with the reads ending at the box around the radius (migration 0026): 4.9 km from Whitefield in
        // eight directions, all in the first ring; 5.2 km is past it.
        var whitefield = await WhitefieldCentreAsync();
        var atEdge = Enumerable.Range(0, 8)
            .Select(octant => OfferAt(0) with { PublicPoint = Towards(octant * 45, 4.9, whitefield) }).ToList();
        var pastEdge = OfferAt(0) with { PublicPoint = Towards(45, 5.2, whitefield) };
        await SeedAsync([.. atEdge, pastEdge]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield"));

        Assert.Equal(5, response.GetProperty("location").GetProperty("radiusKm").GetInt32());
        Assert.Equal(atEdge.Select(offer => offer.Id).Order(), IdsOf(response).Order());
    }

    [Theory]
    [InlineData("&resultKinds=PROVIDER", "branch")]
    [InlineData("&resultKinds=EXACT_OFFER", "fixedCheap,fixedDear,quoted")]
    [InlineData("&minPrice=1000", "fixedDear")]
    [InlineData("&maxPrice=1000", "fixedCheap")]
    [InlineData("&priceType=QUOTE", "quoted")]
    [InlineData("&inStockOnly=true", "fixedCheap")]
    [InlineData("&minRating=4", "fixedCheap")]
    [InlineData("&verifiedOnly=true", "fixedDear,branch")]
    [InlineData("&minRating=3&verifiedOnly=true", "branch")]
    public async Task A_place_query_keeps_only_what_its_filters_match(string filters, string expectedNames)
    {
        // 01 §3.5 on the nearest-first reads: a kind left out isn't read, nor a branch under a price or stock filter;
        // each filter keeps what it passes, whether the planner reads its index (ix_sd_price, migration 0026) or not.
        var whitefield = await WhitefieldCentreAsync();
        var documents = new Dictionary<string, SearchDocumentFacts>
        {
            ["fixedCheap"] = OfferAt(0) with
            {
                PublicPoint = East(1, whitefield),
                PriceType = "FIXED",
                PriceAmount = 500,
                RatingAvg = 4.5m,
                StockStatus = "IN_STOCK",
                StockConfirmedAt = DateTimeOffset.UtcNow
            },
            ["fixedDear"] = OfferAt(0) with
            {
                PublicPoint = East(2, whitefield),
                PriceType = "FIXED",
                PriceAmount = 2000,
                IsVerifiedProvider = true
            },
            ["quoted"] = OfferAt(0) with { PublicPoint = East(3, whitefield), PriceType = "QUOTE" },
            ["branch"] = BranchAt(0, "Whitefield Fans", Fans) with
            {
                PublicPoint = East(1, whitefield),
                IsVerifiedProvider = true,
                RatingAvg = 3.5m
            }
        };
        await SeedAsync([documents["fixedCheap"], documents["fixedDear"], documents["quoted"]], [documents["branch"]]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), NearPlace(whitefield, "whitefield", filters));

        // A branch document's id is its branch's, which its card carries.
        Assert.Equal(expectedNames.Split(',').Select(name => documents[name].Id).Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task A_text_match_skips_the_other_scores_only_when_they_cannot_beat_it()
    {
        // 07 §4.5 f_match is the best of its parts (SearchMatchScores). With the defaults a text match (1.0 or 0.8)
        // beats any similar title or category (at most 0.8), so it skips them; with Text at 0.5 it doesn't, and the
        // category's 0.72 wins. A similar title alone scores its least word similarity × 0.8.
        var inTitle = OfferAt(1, "Havells ceiling fan", Kirana);
        var inDescription = OfferAt(2, "Orient Aeroquiet", Kirana) with { Description = "ceiling fan 1200 mm" };
        var misspelt = OfferAt(3, "Havells ceiling fann", Plumbing);
        var categoryOnly = OfferAt(4, "Orient blower", Kirana);
        await SeedAsync([inTitle, inDescription, misspelt, categoryOnly]);
        var similarity = await TitleSimilarityAsync(misspelt);
        var kirana = new PlannedCategory(Guid.Parse(Kirana), 0.9);

        var defaults = await MatchScoresAsync(new SearchMatchScores(), kirana);
        var lowText = await MatchScoresAsync(new SearchMatchScores { Text = 0.5 }, kirana);

        Assert.Equal(1.0, defaults[inTitle.Id], 6);
        Assert.Equal(0.8, defaults[inDescription.Id], 6);
        Assert.Equal(similarity * 0.8, defaults[misspelt.Id], 6);
        Assert.Equal(0.9 * 0.8, defaults[categoryOnly.Id], 6);
        Assert.Equal(1.0, lowText[inTitle.Id], 6);
        Assert.Equal(0.9 * 0.8, lowText[inDescription.Id], 6);
        Assert.Equal(similarity * 0.8, lowText[misspelt.Id], 6);
    }

    [Fact]
    public async Task A_category_match_skips_the_similar_title_only_when_that_cannot_beat_it()
    {
        // 07 §4.5 f_match, DEC-025: a similar title scores at most 0.8 (SimilarScale), which a document in a category
        // understood for sure already has. In a category understood at 0.5 (0.4), or in none of the query's, the
        // similar title still counts, also when the query names another category for sure.
        var misspelt = OfferAt(1, "Havells ceiling fann", Kirana);
        await SeedAsync([misspelt]);
        var similarity = await TitleSimilarityAsync(misspelt);
        var sureKirana = new PlannedCategory(Guid.Parse(Kirana), 1);
        var unsureKirana = sureKirana with { Confidence = 0.5 };
        var surePlumbing = new PlannedCategory(Guid.Parse(Plumbing), 1);

        var sure = await MatchScoresAsync(new SearchMatchScores(), sureKirana);
        var unsure = await MatchScoresAsync(new SearchMatchScores(), unsureKirana);
        var unsureBesideSure = await MatchScoresAsync(new SearchMatchScores(), surePlumbing, unsureKirana);
        var inAnother = await MatchScoresAsync(new SearchMatchScores(), surePlumbing);

        Assert.InRange(similarity, 0.6, 0.99);
        Assert.Equal(0.8, sure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, unsure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, unsureBesideSure[misspelt.Id], 6);
        Assert.Equal(similarity * 0.8, inAnother[misspelt.Id], 6);
    }

    [Fact]
    public async Task The_planner_keeps_few_titles_to_compare_a_word_with_but_enough_to_use_them()
    {
        // Migration 0027, DEC-025: each title kept in the statistics costs a word similarity whenever a search is
        // planned. A target of 10 keeps a histogram of 11: one of fewer than 10 values Postgres ignores, and guesses
        // how many titles resemble a word.
        var statisticsTargets = await QueryAsync<int>("""
            SELECT attstattarget::int FROM pg_attribute
            WHERE attrelid = 'search.search_documents'::regclass AND attname = 'trigram_text'
            """);

        Assert.Equal([10], statisticsTargets);
    }

    /// <summary>How much the document's title resembles the word of "ceiling fan" it resembles least.</summary>
    private async Task<double> TitleSimilarityAsync(SearchDocumentFacts document) =>
        (await QueryAsync<double>("""
            SELECT least(word_similarity('ceiling', trigram_text), word_similarity('fan', trigram_text))::float8
            FROM search.search_documents WHERE id = @id
            """, new { id = document.Id })).Single();

    /// <summary>The candidates' match scores at 5 km for "ceiling fan" with these categories understood.</summary>
    private async Task<Dictionary<Guid, double>> MatchScoresAsync(SearchMatchScores match,
        params PlannedCategory[] categories)
    {
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = [["ceiling"], ["fan"]],
            TypedKeywords = ["ceiling", "fan"],
            Categories = categories
        };
        await using var reader = await OpenReaderAsync(plan, new SearchOptions { Match = match });
        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);
        return candidates.ToDictionary(candidate => candidate.Id, candidate => candidate.MatchScore);
    }

    /// <summary>A candidate cut, and pages to match it (07 §4.2: no page passes the cut).</summary>
    private static (string, string)[] CandidateLimitOf(int limit)
    {
        var value = limit.ToString(CultureInfo.InvariantCulture);
        return [("Search:RankCandidateLimit", value), ("Search:Paging:SignedInMaxResults", value),
            ("Search:Paging:GuestMaxResults", value), ("Search:Paging:DefaultLimit", value),
            ("Search:Paging:MaxLimit", value)];
    }

    /// <summary>A search from <paramref name="place"/>.</summary>
    private static string NearPlace(GeoPoint place, string query, string extra = "") =>
        string.Create(CultureInfo.InvariantCulture,
            $"/v1/search?q={Uri.EscapeDataString(query)}&lat={place.Lat}&lon={place.Lon}{extra}");

    /// <summary>
    /// A point this far from <paramref name="from"/> (default the origin) at this bearing (degrees clockwise from
    /// north), nearly flat.
    /// </summary>
    private static GeoPoint Towards(double bearingDegrees, double kilometres, GeoPoint? from = null)
    {
        var start = from ?? Origin;
        var bearing = bearingDegrees * Math.PI / 180;
        var kilometresPerDegreeLongitude = KilometresPerDegreeLatitude * Math.Cos(start.Lat * Math.PI / 180);
        return new GeoPoint(start.Lat + (kilometres * Math.Cos(bearing) / KilometresPerDegreeLatitude),
            start.Lon + (kilometres * Math.Sin(bearing) / kilometresPerDegreeLongitude));
    }
}
