using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-034, DEC-024: the probe of a query of only a place looks through a capped number of the nearest storefronts and
/// reads everything the filters pass only when that isn't enough. Whatever it looked at, it must stop at the ring a
/// full count stops at (LOC-03.1, 07 SR-2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchPlaceProbeTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly int[] Ladder = SearchExpansion.DefaultRadiiKm;

    /// <summary>Filters from ones that pass everything to ones that pass almost nothing, each with what it passes.</summary>
    private static readonly (SearchFilters Filters, Func<string, SearchDocumentFacts, bool> Passes)[] FilterCases =
    [
        (new SearchFilters(), (_, _) => true),
        (new SearchFilters { ResultKinds = [ResultKind.Provider] }, (kind, _) => kind == DocKinds.Branch),
        (new SearchFilters { ResultKinds = [ResultKind.ExactOffer] }, (kind, _) => kind == DocKinds.Offer),
        (new SearchFilters { VerifiedOnly = true }, (_, facts) => facts.IsVerifiedProvider),
        (new SearchFilters { MinRating = 4 }, (_, facts) => facts.RatingAvg >= 4),
        (new SearchFilters { MinRating = 4, VerifiedOnly = true },
            (_, facts) => facts.RatingAvg >= 4 && facts.IsVerifiedProvider),
        (new SearchFilters { ResultKinds = [ResultKind.Provider], PriceTypes = ["FIXED"] }, (_, _) => false)
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task The_probe_stops_at_the_ring_a_full_count_stops_at(int randomSeed)
    {
        var random = new Random(randomSeed);
        var offers = Enumerable.Range(0, 40).Select(_ => Scattered(OfferAt(0), random)).ToList();
        var branches = Enumerable.Range(0, 40)
            .Select(_ => Scattered(BranchAt(0, "Fan shop", Fans), random)).ToList();
        await SeedAsync(offers, branches);

        foreach (var (filters, passes) in FilterCases)
        {
            var passing = offers.Where(facts => passes(DocKinds.Offer, facts))
                .Concat(branches.Where(facts => passes(DocKinds.Branch, facts))).Select(facts => facts.Id).ToArray();
            // A look that almost never holds enough, one that sometimes does, and one past every storefront.
            foreach (var nearestLookLimit in new[] { 4, 20, 2000 })
            {
                var expansion = new SearchExpansion { MinCount = 4, MinExact = 3, NearestLookLimit = nearestLookLimit };
                var expected = UpToTheFirstEnough(await FullCountAsync(passing, expansion), expansion);

                var rings = UpToTheFirstEnough(await ProbeAsync(filters, expansion), expansion);

                // The rings before it are counted exactly; in the first that is enough, one count at its minimum is.
                Assert.Equal(expected.Select(ring => (ring.RadiusKm, expansion.IsEnough(ring))),
                    rings.Select(ring => (ring.RadiusKm, expansion.IsEnough(ring))));
                Assert.Equal(expected.Where(ring => !expansion.IsEnough(ring)),
                    rings.Where(ring => !expansion.IsEnough(ring)));
            }
        }
    }

    [Fact]
    public async Task A_branch_found_by_its_storefront_and_its_area_counts_once()
    {
        // Counted twice, the hybrid alone would look like enough (MinCount 2), and the verified branch at 30 km, past
        // the nearest two storefronts, would never be read.
        var hybrid = Verified(1) with { LocationType = "HYBRID", CoverageGeoJson = SquareAround(Origin, 8) };
        var unverified = BranchAt(2, "Fan shop", Fans);
        await SeedAsync([], [hybrid, unverified, Verified(30)]);
        var expansion = new SearchExpansion { MinCount = 2, NearestLookLimit = 2 };

        var rings = await ProbeAsync(new SearchFilters { VerifiedOnly = true }, expansion);

        Assert.Equal([new RingCount(5, 1, 0), new RingCount(10, 1, 0), new RingCount(20, 1, 0),
            new RingCount(50, 2, 0)], rings);

        static SearchDocumentFacts Verified(double kilometresEast) =>
            BranchAt(kilometresEast, "Fan shop", Fans) with { IsVerifiedProvider = true };
    }

    [Fact]
    public async Task Filters_that_leave_no_kind_find_nothing()
    {
        // A price type is an offer's and PROVIDER a branch's (01 §3.5): no document can pass both.
        await SeedAsync([OfferAt(1) with { PriceType = "FIXED", PriceAmount = 500 }], [BranchAt(1, "Fan shop", Fans)]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(),
            Near("koramangala", "&resultKinds=PROVIDER&priceType=FIXED"));

        Assert.Empty(ResultsOf(response));
    }

    private async Task<IReadOnlyList<RingCount>> ProbeAsync(SearchFilters filters, SearchExpansion expansion)
    {
        var store = new PostgresSearchDocumentStore(new NpgsqlConnectionFactory(Database.DataSource),
            new SearchOptions { Expansion = expansion });
        var plan = new SearchPlan
        {
            OriginLat = Origin.Lat,
            OriginLon = Origin.Lon,
            Keywords = [],
            TypedKeywords = [],
            Categories = [],
            FilterCategoryIds = [],
            Filters = filters,
            StockWindows = new Dictionary<Guid, TimeSpan>(),
            DefaultStockWindow = TimeSpan.FromHours(72),
            Now = DateTimeOffset.UtcNow
        };
        return await store.ProbeAsync(plan, Ladder, CancellationToken.None);
    }

    /// <summary>Every ring's counts, from reading all of these documents, capped as the probe caps them.</summary>
    private async Task<IReadOnlyList<RingCount>> FullCountAsync(Guid[] passing, SearchExpansion expansion) =>
        await QueryAsync<RingCount>("""
            SELECT ring.km AS radiusKm, least(count(d.id), @minCount)::int AS firstPartyCount,
              least(count(d.id) FILTER (WHERE d.doc_kind = 'OFFER'), @minExact)::int AS exactCount
            FROM unnest(@ladder::int[]) AS ring(km)
            CROSS JOIN (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography AS place) AS origin
            LEFT JOIN search.search_documents d ON d.id = ANY(@passing)
              AND (ST_Distance(d.public_point, origin.place, false) <= ring.km * 1000.0
                   OR ST_Covers(d.coverage::geometry, origin.place::geometry))
            GROUP BY ring.km ORDER BY ring.km
            """, new
        {
            ladder = Ladder,
            lon = Origin.Lon,
            lat = Origin.Lat,
            passing,
            minCount = expansion.MinCount,
            minExact = expansion.MinExact
        });

    private static List<RingCount> UpToTheFirstEnough(IReadOnlyList<RingCount> rings, SearchExpansion expansion)
    {
        var sparse = rings.TakeWhile(ring => !expansion.IsEnough(ring)).ToList();
        return [.. sparse, .. rings.Skip(sparse.Count).Take(1)];
    }

    /// <summary>
    /// Up to 65 km east or west (past the largest ring and its box), a few verified or rated 4 and above, and some
    /// with a service area that may or may not reach the origin, a few of those without a storefront.
    /// </summary>
    private static SearchDocumentFacts Scattered(SearchDocumentFacts facts, Random random)
    {
        var point = East((random.NextDouble() * 130) - 65);
        var hasArea = random.NextDouble() < 0.1;
        var hasStorefront = !hasArea || random.NextDouble() < 0.5;
        return facts with
        {
            LocationType = (hasArea, hasStorefront) switch
            {
                (false, _) => "STOREFRONT",
                (true, true) => "HYBRID",
                _ => "SERVICE_AREA_ONLY"
            },
            PublicPoint = hasStorefront ? point : null,
            CoverageGeoJson = hasArea ? SquareAround(point, 30) : null,
            IsVerifiedProvider = random.NextDouble() < 0.2,
            RatingAvg = random.NextDouble() < 0.3 ? 4.5m : 3m
        };
    }
}
