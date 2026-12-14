using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-042 (architect review §11 q2, design §5): the daily count of the sitemap's category × locality pairs, over the
/// profile seed's branches with search documents written here, and <c>GET /v1/sitemap/category-localities</c>.
/// A branch counts in its own locality and in each locality whose centre its service area covers, in its documents'
/// categories and every category above them, once.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SitemapPairRefreshTests(PostgresFixture database) : IAsyncLifetime
{
    // A category with a parent, and its sibling (ST-023's launch catalog).
    private const string DanceClasses = "0193b000-0000-7000-8000-000000005001";
    private const string Bharatanatyam = "0193b000-0000-7000-8000-000000005002";
    private const string Kuchipudi = "0193b000-0000-7000-8000-000000005003";
    private const string JayanagarSlug = "jayanagar";

    public async Task InitializeAsync()
    {
        // Search tests leave documents and public branches behind (SearchApiTestBase replaces them on its next seed):
        // only this test's documents and the profile seed's branches count here.
        await ExecuteAsync("""
            DELETE FROM search.search_documents;
            DELETE FROM search.sitemap_category_localities;
            DELETE FROM provider.branches WHERE business_id IN
              (SELECT id FROM provider.businesses WHERE slug LIKE 'search-seed-%');
            DELETE FROM provider.businesses WHERE slug LIKE 'search-seed-%';
            """);
        await WriteAsync(database.DataSource);
        // The closed branch joins Koramangala, so three public branches are there.
        await ExecuteAsync(
            "UPDATE provider.branches SET locality_id = @Koramangala::uuid WHERE id = @BranchOfClosed::uuid",
            new { Koramangala, BranchOfClosed });
        await WriteDocumentAsync(Storefront, MainBusiness, [Bharatanatyam]);
        await WriteDocumentAsync(Storefront, MainBusiness, [Kuchipudi]); // an offer in the sibling
        await WriteDocumentAsync(ServiceAreaOnly, MainBusiness, [Bharatanatyam], coversSlug: JayanagarSlug);
        await WriteDocumentAsync(BranchOfClosed, ClosedBusiness, [Bharatanatyam]);
        // Neither counts: a document no search finds, and one of a branch that isn't public.
        await WriteDocumentAsync(Storefront, MainBusiness, [Bharatanatyam], isSearchable: false,
            coversSlug: JayanagarSlug);
        await WriteDocumentAsync(HiddenBranch, MainBusiness, [Bharatanatyam], coversSlug: JayanagarSlug);
    }

    public async Task DisposeAsync()
    {
        await ExecuteAsync("DELETE FROM search.search_documents; DELETE FROM search.sitemap_category_localities;");
        await DeleteAsync(database.DataSource);
    }

    [Fact]
    public async Task A_pair_is_kept_with_enough_branches_counted_once_each_up_the_category_tree()
    {
        await RunAsync(new SitemapPairOptions());

        // Koramangala has three branches in Bharatanatyam and so in Dance classes, where the storefront's Kuchipudi
        // offer doesn't count it twice; Kuchipudi has only it. Jayanagar has one, under the minimum of 3.
        var koramangala = await LocalityIdAsync("koramangala");
        Assert.Equal(new[] { (DanceClasses, koramangala, 3), (Bharatanatyam, koramangala, 3) }, await PairsAsync());
    }

    [Fact]
    public async Task A_service_area_counts_in_each_locality_whose_centre_it_covers()
    {
        await RunAsync(new SitemapPairOptions { MinimumFirstPartyCount = 1 });

        var pairs = await PairsAsync();
        var jayanagar = await LocalityIdAsync(JayanagarSlug);
        Assert.Contains((Bharatanatyam, jayanagar, 1), pairs);
        Assert.Contains((DanceClasses, jayanagar, 1), pairs);
        Assert.Contains((Kuchipudi, await LocalityIdAsync("koramangala"), 1), pairs);
    }

    [Theory]
    [InlineData(Bharatanatyam)] // the document's own category
    [InlineData(DanceClasses)]  // the category above it
    public async Task An_inactive_category_stops_the_count_going_up_the_tree(string inactiveCategoryId)
    {
        // The search's category filter takes only the visible subtree: Dance classes in Jayanagar has only the service
        // area's Bharatanatyam document, which no longer counts for it.
        await ExecuteAsync("UPDATE taxonomy.categories SET is_active = false WHERE id = @inactiveCategoryId::uuid",
            new { inactiveCategoryId });
        try
        {
            await RunAsync(new SitemapPairOptions { MinimumFirstPartyCount = 1 });
        }
        finally
        {
            await ExecuteAsync("UPDATE taxonomy.categories SET is_active = true WHERE id = @inactiveCategoryId::uuid",
                new { inactiveCategoryId });
        }

        var jayanagar = await LocalityIdAsync(JayanagarSlug);
        Assert.DoesNotContain((DanceClasses, jayanagar, 1), await PairsAsync());
    }

    [Fact]
    public async Task A_rerun_replaces_the_pairs_and_keeps_their_new_time()
    {
        await RunAsync(new SitemapPairOptions { MinimumFirstPartyCount = 1 });
        await ExecuteAsync(
            "UPDATE search.search_documents SET is_searchable = false WHERE branch_id = @ServiceAreaOnly::uuid",
            new { ServiceAreaOnly });

        await RunAsync(new SitemapPairOptions { MinimumFirstPartyCount = 1 }, Now.AddDays(1));

        var jayanagar = await LocalityIdAsync(JayanagarSlug);
        Assert.DoesNotContain(await PairsAsync(), pair => pair.LocalityId == jayanagar);
        Assert.Equal(new[] { Now.AddDays(1).UtcDateTime }, await QueryAsync<DateTime>(
            "SELECT DISTINCT refreshed_at FROM search.sitemap_category_localities"));
    }

    [Fact]
    public async Task The_answer_names_shown_pairs_by_slug_and_is_cached_for_an_hour()
    {
        await RunAsync(new SitemapPairOptions());
        // A pair of a category or locality the taxonomy doesn't have is left out.
        await ExecuteAsync("""
            INSERT INTO search.sitemap_category_localities (category_id, locality_id, first_party_count, refreshed_at)
            VALUES (gen_random_uuid(), @koramangala, 9, @now), (@Plumbing::uuid, gen_random_uuid(), 9, @now)
            """, new { koramangala = await LocalityIdAsync("koramangala"), Plumbing, now = Now.UtcDateTime });
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync("/v1/sitemap/category-localities");

        Assert.Equal("public, max-age=3600", response.Headers.CacheControl?.ToString());
        var body = await JsonOfAsync(response);
        var items = body.GetProperty("items").EnumerateArray()
            .Select(item => (item.GetProperty("categorySlug").GetString(), item.GetProperty("localitySlug").GetString(),
                item.GetProperty("firstPartyCount").GetInt32(), item.EnumerateObject().Count()))
            .ToList();
        Assert.Equal([("bharatanatyam", "koramangala", 3, 3), ("dance-classes", "koramangala", 3, 3)], items);
        Assert.Equal("2026-12-14T06:30:00Z", body.GetProperty("refreshedAt").GetString());
    }

    [Fact]
    public async Task A_parent_categorys_areas_count_its_childrens_places()
    {
        // DEC-037: the city page of Dance classes lists Koramangala, where its places are all Bharatanatyam and
        // Kuchipudi ones, each branch once.
        await RunAsync(new SitemapPairOptions());
        await using var factory = CreateFactory(database);

        var body = await JsonOfAsync(
            await factory.CreateClient().GetAsync("/v1/sitemap/category-localities/dance-classes"));

        var areas = body.GetProperty("items").EnumerateArray()
            .Select(area =>
                (area.GetProperty("localitySlug").GetString(), area.GetProperty("firstPartyCount").GetInt32()))
            .ToList();
        Assert.Equal([("koramangala", 3)], areas);
    }

    [Fact]
    public async Task With_no_pairs_the_answer_is_empty_and_has_no_time()
    {
        await using var factory = CreateFactory(database);

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync("/v1/sitemap/category-localities"));

        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("refreshedAt").ValueKind);
    }

    private async Task RunAsync(SitemapPairOptions options, DateTimeOffset? now = null)
    {
        var clock = new TestClock();
        clock.Advance((now ?? Now) - clock.UtcNow);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var job = new JobExecution(Guid.NewGuid(), SitemapPairRefreshJob.JobTypeName, "{}", 1, null, connection,
            transaction);
        await new SitemapPairRefreshJob(clock, options).HandleAsync(job, CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<List<(string CategoryId, Guid LocalityId, int Count)>> PairsAsync() =>
        (await QueryAsync<(Guid, Guid, int)>("""
            SELECT category_id, locality_id, first_party_count FROM search.sitemap_category_localities
            ORDER BY category_id, locality_id
            """)).Select(pair => (pair.Item1.ToString(), pair.Item2, pair.Item3)).ToList();

    private async Task<Guid> LocalityIdAsync(string slug) =>
        (await QueryAsync<Guid>("SELECT id FROM taxonomy.localities WHERE slug = @slug", new { slug })).Single();

    // A service area is a 500 m circle around the centre of the locality named, as the indexer would write it.
    private Task WriteDocumentAsync(string branchId, string businessId, string[] categoryIds,
        bool isSearchable = true, string? coversSlug = null) =>
        ExecuteAsync("""
            INSERT INTO search.search_documents (id, doc_kind, branch_id, business_id, category_ids, location_type,
              coverage, title, tsv, trigram_text, is_verified_provider, management_status, operational_status,
              is_searchable, source_version)
            SELECT gen_random_uuid(), 'BRANCH', @branchId::uuid, @businessId::uuid, @categoryIds::uuid[],
              CASE WHEN @coversSlug::text IS NULL THEN 'STOREFRONT' ELSE 'SERVICE_AREA_ONLY' END,
              (SELECT ST_Multi(ST_Buffer(locality.centroid, 500)::geometry)::geography
               FROM taxonomy.localities locality WHERE locality.slug = @coversSlug),
              'Test document', ''::tsvector, 'test document', false, 'MANAGED', 'ACTIVE', @isSearchable, 1
            """, new { branchId, businessId, categoryIds, isSearchable, coversSlug });

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<List<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }
}
