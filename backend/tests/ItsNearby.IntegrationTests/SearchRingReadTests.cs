using Dapper;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-025: a ring read at once is counted from its candidates, a wider or cut one by the probe's SQL, and the radius
/// must not depend on which (LOC-03.1, 07 SR-2). A search whose count was abandoned reads on over its connection (07
/// SR-7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchRingReadTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Theory]
    [InlineData(5, false, 5, 3)]
    [InlineData(10, false, 9, 6)]
    [InlineData(20, false, 13, 9)]
    [InlineData(5, true, 2, 1)] // DEC-110: when shops are asked for, no offer counts, and only those within the ring
    [InlineData(10, true, 3, 2)] // are the shops of which three are enough
    [InlineData(20, true, 4, 3)]
    public async Task The_relevant_candidates_of_a_ring_are_what_the_probe_counts(int radiusKm, bool asksForShop,
        int expectedFirstParty, int expectedExact)
    {
        // "ceiling fan" with Kirana understood at 0.6. In each ring: a shop and an offer by title (1), an offer by its
        // text (0.8) and one by a similar title (0.6), and one by category alone (0.48: under 0.5, so never counted).
        // A shop past every ring whose service area covers the origin counts in all of them (07 SD-3).
        var offers = new List<SearchDocumentFacts>();
        var branches = new List<SearchDocumentFacts>
        {
            BranchAt(30, "Ceiling fan fitters", Plumbing) with
            {
                LocationType = "HYBRID",
                CoverageGeoJson = SquareAround(Origin, 2)
            }
        };
        foreach (var kilometres in new[] { 3, 8, 15 })
        {
            branches.Add(BranchAt(kilometres, "Ceiling fan shop", Plumbing));
            offers.Add(OfferAt(kilometres, "Havells ceiling fan", Plumbing));
            offers.Add(OfferAt(kilometres, "Orient Aeroquiet", Plumbing) with { Description = "ceiling fan 1200 mm" });
            offers.Add(OfferAt(kilometres, "Havells ceiling fann", Plumbing));
            offers.Add(OfferAt(kilometres, "Orient blower", Kirana));
        }
        await SeedAsync(offers, branches);
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = [["ceiling"], ["fan"]],
            TypedKeywords = ["ceiling", "fan"],
            Categories = [new PlannedCategory(Guid.Parse(Kirana), 0.6)],
            AsksForShop = asksForShop
        };
        // Caps past every count, so the probe's SQL counts all of them.
        var options = new SearchOptions { Expansion = new SearchExpansion { MinCount = 100, MinExact = 100 } };
        await using var reader = await OpenReaderAsync(plan, options);

        var ring = new SearchRing(radiusKm, await reader.FindCandidatesAsync(radiusKm, CancellationToken.None));
        var probed = await reader.CountRingsAsync([radiusKm], CancellationToken.None);

        Assert.Equal(new RingCount(radiusKm, expectedFirstParty, expectedExact), Assert.Single(probed));
        Assert.Equal(probed[0], RingCount.Of(ring, options.Expansion.MinRelevance, plan.ListsShops));
        Assert.True(ring.Candidates.Count > expectedFirstParty, "The irrelevant offers are candidates too.");
    }

    [Theory]
    [InlineData(false, DocKinds.Offer)]
    [InlineData(true, DocKinds.Branch)]
    public async Task What_is_asked_for_is_what_a_cut_ring_keeps(bool asksForShop, string keptKind) // DEC-110
    {
        await SeedAsync([OfferAt(1), OfferAt(2)],
            [BranchAt(3, "Ceiling fans", Fans), BranchAt(4, "Ceiling fans", Fans)]);
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = [["ceiling"], ["fan"]],
            TypedKeywords = ["ceiling", "fan"],
            AsksForShop = asksForShop
        };
        await using var reader = await OpenReaderAsync(plan, new SearchOptions { RankCandidateLimit = 2 });

        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);

        Assert.Equal([keptKind, keptKind], candidates.Select(candidate => candidate.DocKind));
    }

    [Fact]
    public async Task A_cut_ring_of_shops_keeps_them_before_the_businesses_that_only_come_to_you() // BUG-012
    {
        var shop = BranchAt(4, "Ceiling fans", Fans);
        await SeedAsync([], [Visiting(BranchAt(1, "Ceiling fans", Fans)), shop]);
        var plan = PlanOfOnlyAPlace() with
        {
            Keywords = [["ceiling"], ["fan"]],
            TypedKeywords = ["ceiling", "fan"],
            AsksForShop = true
        };
        await using var reader = await OpenReaderAsync(plan, new SearchOptions { RankCandidateLimit = 1 });

        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);

        Assert.Equal(shop.Id, Assert.Single(candidates).Id);
    }

    [Fact]
    public async Task A_search_reads_on_over_its_connection_after_an_abandoned_count()
    {
        // 07 SR-7: the count waits for a lock until its time is up; the 10 km read that follows then has to work.
        var offer = OfferAt(8);
        await SeedAsync([offer]);
        await using var reader = await OpenReaderAsync(PlanOfOnlyAPlace(), new SearchOptions());
        await using (var locking = await Database.DataSource.OpenConnectionAsync())
        await using (await locking.BeginTransactionAsync())
        {
            await locking.ExecuteAsync("LOCK TABLE search.search_documents IN ACCESS EXCLUSIVE MODE");
            using var probeTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => reader.CountRingsAsync([10, 20, 50], probeTimeout.Token));
        }

        var candidates = await reader.FindCandidatesAsync(10, CancellationToken.None);

        Assert.Equal(offer.Id, Assert.Single(candidates).Id);
    }
}
