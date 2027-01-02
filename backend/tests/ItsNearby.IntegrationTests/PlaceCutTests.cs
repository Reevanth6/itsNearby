using System.Globalization;
using Dapper;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-089, BUG-090 (design Docs/design/BUG-089-place-reads.md): the candidates of a query of only a place are read in
/// the order of the cut and no further than it, and are the same list, in the same order, as reading every match,
/// sorting and cutting gives (07 SR-2 step 3).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PlaceCutTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private const int RadiusKm = 5;

    /// <summary>Inside the box around the radius, past the radius itself.</summary>
    private static readonly GeoPoint InBoxPastRadius = Towards(45, 6.5);

    /// <summary>Every match of the plan's kinds and verification, one row each, in the order of the cut.</summary>
    private const string EveryMatchInOrderSql = """
        SELECT listed.id
        FROM (SELECT d.id, d.doc_kind, ST_Covers(d.coverage::geometry, origin.point) AS covers,
                CASE WHEN ST_Distance(d.public_point, origin.point::geography, false) <= @radiusMeters
                     THEN ST_Distance(d.public_point, origin.point::geography, false) END AS meters
              FROM search.search_documents AS d
              CROSS JOIN (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326) AS point) AS origin
              WHERE d.is_searchable AND (d.valid_until IS NULL OR d.valid_until > @now)
                AND d.doc_kind = ANY(@kinds) AND (NOT @verifiedOnly OR d.is_verified_provider)) AS listed
        WHERE listed.meters IS NOT NULL OR listed.covers
        ORDER BY listed.doc_kind = 'OFFER' DESC, coalesce(listed.meters, 0), listed.id
        """;

    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(ResultKind.ExactOffer, false)]
    [InlineData(ResultKind.Provider, false)]
    [InlineData(ResultKind.Provider, true)]
    public async Task Wherever_the_cut_falls_the_list_is_the_first_of_every_match_in_order(ResultKind? kind,
        bool verifiedOnly)
    {
        var (offers, branches) = Neighbourhood();
        await SeedAsync(offers, branches);
        await StoreHighestIdsFirstAsync();
        var plan = PlanOfOnlyAPlace() with
        {
            Filters = new SearchFilters
            {
                ResultKinds = kind is { } asked ? [asked] : [],
                VerifiedOnly = verifiedOnly
            }
        };
        var everyMatch = await QueryAsync<Guid>(EveryMatchInOrderSql, new
        {
            lat = Origin.Lat,
            lon = Origin.Lon,
            radiusMeters = RadiusKm * 1000.0,
            now = plan.Now,
            verifiedOnly,
            kinds = new[] { plan.IncludesOffers ? DocKinds.Offer : "", plan.IncludesBranches ? DocKinds.Branch : "" }
        });

        // Each place the cut can fall at: within a read, where one ends and the next starts, and past the last.
        for (var limit = 1; limit <= everyMatch.Count + 1; limit++)
        {
            var listed = (await CandidatesAsync(plan, limit)).Select(candidate => candidate.Id).ToList();

            Assert.True(everyMatch.Take(limit).SequenceEqual(listed), $"The list differs when cut at {limit}.");
        }
    }

    [Fact]
    public async Task A_document_is_listed_once_by_its_storefront_in_the_radius_else_by_its_area()
    {
        var near = AreaAround(Origin, OfferAt(1));
        var far = AreaAround(Origin, OfferAt(30));
        var neither = AreaAround(East(40), OfferAt(30));
        var besideTheArea = AreaAround(East(3), OfferAt(30), sideKm: 5.9);
        var onlyItsBox = BesideTriangle(OfferAt(30));
        var pastRadius = OfferAt(0) with { PublicPoint = InBoxPastRadius };
        await SeedAsync([near, far, neither, besideTheArea, onlyItsBox, pastRadius]);

        var listed = await CandidatesAsync(PlanOfOnlyAPlace(), limit: 10);

        Assert.Equal([far.Id, near.Id], listed.Select(candidate => candidate.Id));
        Assert.Equal([true, true], listed.Select(candidate => candidate.CoversOrigin));
        Assert.Null(listed[0].DistanceKm);
        Assert.Equal(1, listed[1].DistanceKm!.Value, precision: 1);
    }

    [Fact]
    public async Task Areas_are_checked_only_until_the_list_is_full()
    {
        // BUG-090: with full catalogs each of 33,895 offers' areas was checked, to keep 1,000.
        await SeedAsync(Enumerable.Range(0, 60).Select(_ => AreaAround(Origin, OfferAt(30))).ToList());
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var reader = new PostgresSearchDocumentReader(connection, PlanOfOnlyAPlace(), OptionsOf(7));
        var command = reader.CandidatesCommand(RadiusKm, CancellationToken.None);

        var plan = (await connection.QueryAsync<string>(new CommandDefinition(
            "EXPLAIN (ANALYZE, COSTS OFF, TIMING OFF) " + command.CommandText, command.Parameters))).ToList();

        Assert.Contains(plan, line => line.Contains("Function Scan on unnest in_cell (actual rows=7 loops=1)",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task Verified_documents_have_indexes_by_where_they_are_and_none_by_kind()
    {
        // One by kind had the planner read every verified document to find those in one cell. The columns and
        // conditions are ones no stock, price confirmation or live status changes, so those writes stay HOT (07 SD-7).
        var definitions = await QueryAsync<string>("""
            SELECT indexdef FROM pg_indexes
            WHERE schemaname = 'search' AND tablename = 'search_documents' AND indexdef LIKE '%is_verified_provider%'
            ORDER BY indexname
            """);

        Assert.Equal(
        [
            "CREATE INDEX gix_sd_verified_cells ON search.search_documents USING gin (location_cells)"
                + " WHERE (is_searchable AND is_verified_provider)",
            "CREATE INDEX gx_sd_verified_branch_point ON search.search_documents USING gist (public_point)"
                + " WHERE (is_searchable AND is_verified_provider AND (doc_kind = 'BRANCH'::text))"
        ], definitions);
    }

    /// <summary>
    /// Offers and branches in reach in each way, and beside each way one that isn't. Every second one is verified, and
    /// six offers of one shop and two branches of one building share a point.
    /// </summary>
    private static (List<SearchDocumentFacts> Offers, List<SearchDocumentFacts> Branches) Neighbourhood()
    {
        var offers = Ways(kilometres => OfferAt(kilometres), sharingAPoint: 6);
        offers.Insert(0, AreaAround(Origin, OfferAt(30)) with { ValidUntil = DateTimeOffset.UtcNow.AddDays(-1) });
        return (Alternately(offers), Alternately(Ways(kilometres => BranchAt(kilometres, "Fan shop", Fans), 2)));

        static List<SearchDocumentFacts> Alternately(List<SearchDocumentFacts> documents) =>
            documents.Select((facts, index) => facts with { IsVerifiedProvider = index % 2 == 0 }).ToList();
    }

    private static List<SearchDocumentFacts> Ways(Func<double, SearchDocumentFacts> at, int sharingAPoint) =>
    [
        at(3),
        .. Enumerable.Range(0, sharingAPoint).Select(_ => at(2)),
        at(0) with { PublicPoint = InBoxPastRadius },
        AreaAround(East(3), at(30), sideKm: 5.9),
        BesideTriangle(at(30)),
        .. Enumerable.Range(0, 4).Select(_ => Visiting(at(0))),
        AreaAround(Origin, at(1)),
        AreaAround(Origin, at(30)),
        at(4),
        at(7)
    ];

    /// <summary>The document with a storefront where it is and a square service area around this point.</summary>
    private static SearchDocumentFacts AreaAround(GeoPoint centre, SearchDocumentFacts facts, double sideKm = 8) =>
        facts with { LocationType = "HYBRID", CoverageGeoJson = SquareAround(centre, sideKm) };

    /// <summary>
    /// A triangular area whose long side passes 1 km from the origin: only the box around it holds that.
    /// </summary>
    private static SearchDocumentFacts BesideTriangle(SearchDocumentFacts facts)
    {
        var longSideMiddle = Towards(135, 1);
        GeoPoint[] corners =
        [
            Towards(45, 5, longSideMiddle), Towards(225, 5, longSideMiddle), Towards(135, 4),
            Towards(45, 5, longSideMiddle),
        ];
        var ring = string.Join(",", corners.Select(corner =>
            string.Create(CultureInfo.InvariantCulture, $"[{corner.Lon},{corner.Lat}]")));
        return facts with
        {
            LocationType = "HYBRID",
            CoverageGeoJson = $$"""{"type":"Polygon","coordinates":[[{{ring}}]]}"""
        };
    }

    /// <summary>
    /// The indexer stores documents by rising id, so a read that forgot to sort would look sorted: store them the other
    /// way round.
    /// </summary>
    private Task StoreHighestIdsFirstAsync() => ExecuteAsync("""
        DO $$
        DECLARE written_columns text;
        BEGIN
          SELECT string_agg(quote_ident(column_name), ', ') INTO written_columns FROM information_schema.columns
          WHERE table_schema = 'search' AND table_name = 'search_documents' AND is_generated = 'NEVER';
          CREATE TEMP TABLE moved_documents ON COMMIT DROP AS SELECT * FROM search.search_documents;
          DELETE FROM search.search_documents;
          EXECUTE format('INSERT INTO search.search_documents (%1$s) SELECT %1$s FROM moved_documents ORDER BY id DESC',
            written_columns);
        END $$;
        """);

    private async Task<IReadOnlyList<SearchCandidate>> CandidatesAsync(SearchPlan plan, int limit)
    {
        await using var reader = await OpenReaderAsync(plan, OptionsOf(limit));
        return await reader.FindCandidatesAsync(RadiusKm, CancellationToken.None);
    }

    private static SearchOptions OptionsOf(int candidateLimit) => new() { RankCandidateLimit = candidateLimit };
}
