using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-042 (architect review §11 q2): <c>GET /v1/sitemap/branches</c> over the profile seed. Only public branches,
/// 1 000 a page by id, each with its id, its business's slug, its last update and whether it is permanently closed
/// (DEC-042), and nothing else (security review ST-042: an allowlist on the sitemap answers).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SitemapBranchApiTests(PostgresFixture database) : IAsyncLifetime
{
    // The extra branches of the paging test sort after the profile seed's (0194c040-…).
    private const string ExtraBranchIdPrefix = "0194c042-";

    private static readonly string[] PublicBranches = [Storefront, ServiceAreaOnly, BranchOfClosed];

    public async Task InitializeAsync()
    {
        // Search tests leave public branches behind (SearchApiTestBase replaces them on its next seed).
        await ExecuteAsync("""
            DELETE FROM provider.branches WHERE business_id IN
              (SELECT id FROM provider.businesses WHERE slug LIKE 'search-seed-%');
            DELETE FROM provider.businesses WHERE slug LIKE 'search-seed-%';
            """);
        await WriteAsync(database.DataSource);
    }

    public async Task DisposeAsync()
    {
        await ExecuteAsync("DELETE FROM provider.branches WHERE id::text LIKE @prefix",
            new { prefix = ExtraBranchIdPrefix + "%" });
        await DeleteAsync(database.DataSource);
    }

    [Fact]
    public async Task Public_branches_are_listed_with_their_slug_and_last_update_and_nothing_else()
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync("/v1/sitemap/branches");

        Assert.Equal("public, max-age=3600", response.Headers.CacheControl?.ToString());
        var body = await JsonOfAsync(response);
        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(PublicBranches.Order(StringComparer.Ordinal), items.Select(IdOf));
        Assert.All(items, item => Assert.Equal(["id", "isPermanentlyClosed", "lastUpdatedAt", "slug"],
            item.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
        var storefront = items.Single(item => IdOf(item) == Storefront);
        Assert.Equal("st040-sharma-plumbing", storefront.GetProperty("slug").GetString());
        Assert.Equal(Now.AddDays(-2), storefront.GetProperty("lastUpdatedAt").GetDateTimeOffset());
        Assert.All(items, item => Assert.False(item.GetProperty("isPermanentlyClosed").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task A_permanently_closed_branch_is_marked()
    {
        await ExecuteAsync(
            "UPDATE provider.businesses SET operational_status = 'PERMANENTLY_CLOSED' WHERE id = @id::uuid",
            new { id = ClosedBusiness });
        await using var factory = CreateFactory(database);

        var items = await ItemsOfAsync(await factory.CreateClient().GetAsync("/v1/sitemap/branches"));

        Assert.Equal([BranchOfClosed], items.Where(item => item.GetProperty("isPermanentlyClosed").GetBoolean())
            .Select(IdOf));
    }

    [Fact]
    public async Task A_page_holds_a_thousand_and_its_cursor_continues_after_the_last_id()
    {
        await ExecuteAsync("""
            INSERT INTO provider.branches (id, business_id, name, location_type, public_point, status, updated_at)
            SELECT (@prefix || '0000-7000-8000-' || lpad(to_hex(n), 12, '0'))::uuid, @business::uuid, 'Extra ' || n,
                   'STOREFRONT', ST_GeogFromText('POINT(77.6 12.9)'), 'PUBLISHED', now()
            FROM generate_series(1, @count) AS n
            """, new { prefix = ExtraBranchIdPrefix, business = MainBusiness, count = SitemapBranchStore.PageSize });
        await using var factory = CreateFactory(database);
        var client = factory.CreateClient();

        var first = await JsonOfAsync(await client.GetAsync("/v1/sitemap/branches"));
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await JsonOfAsync(await client.GetAsync($"/v1/sitemap/branches?cursor={cursor}"));

        var firstIds = first.GetProperty("items").EnumerateArray().Select(IdOf).ToList();
        var secondIds = second.GetProperty("items").EnumerateArray().Select(IdOf).ToList();
        Assert.Equal((SitemapBranchStore.PageSize, PublicBranches.Length), (firstIds.Count, secondIds.Count));
        Assert.Equal(firstIds.Concat(secondIds).Order(StringComparer.Ordinal), firstIds.Concat(secondIds));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
    }

    [Theory]
    [InlineData("not+base64")]
    [InlineData("AAAA")]                   // three bytes, not an id
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAA")] // seventeen bytes
    public async Task A_cursor_that_is_not_an_id_is_refused(string cursor)
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/sitemap/branches?cursor={cursor}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_cursor", await CodeOfAsync(response));
    }

    private static string? IdOf(JsonElement item) => item.GetProperty("id").GetString();

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }
}
