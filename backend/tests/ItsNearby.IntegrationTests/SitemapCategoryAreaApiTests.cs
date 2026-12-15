using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-043 (design ST-042 §15-§17): <c>GET /v1/sitemap/category-localities/{categorySlug}?lang=</c>, one category's
/// counted areas for its city page and its area pages, read from the daily table (counted by the job, tested in
/// <see cref="SitemapPairRefreshTests"/>) and named from the gazetteer.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SitemapCategoryAreaApiTests(PostgresFixture database) : IAsyncLifetime
{
    private const string DanceClasses = "0193b000-0000-7000-8000-000000005001";
    private const string Bharatanatyam = "0193b000-0000-7000-8000-000000005002";
    private const string AreasOfBharatanatyam = "/v1/sitemap/category-localities/bharatanatyam";

    public async Task InitializeAsync()
    {
        await ExecuteAsync("DELETE FROM search.sitemap_category_localities");
        // Sidhartha Colony has no Kannada name; the random locality id is one the gazetteer doesn't have. The tied
        // areas go in against slug order and the busiest isn't first by slug, so neither order passes by chance.
        await ExecuteAsync("""
            INSERT INTO search.sitemap_category_localities (category_id, locality_id, first_party_count, refreshed_at)
            (SELECT @Bharatanatyam::uuid, locality.id, area.count, @now
            FROM (VALUES (1, 'sidhartha-colony', 4), (2, 'jayanagar', 4), (3, 'koramangala', 9))
              AS area(position, slug, count)
            JOIN taxonomy.localities locality ON locality.slug = area.slug
            ORDER BY area.position)
            UNION ALL SELECT @Bharatanatyam::uuid, gen_random_uuid(), 20, @now
            UNION ALL SELECT @DanceClasses::uuid, (SELECT id FROM taxonomy.localities WHERE slug = 'koramangala'), 13,
              @now
            """, new { Bharatanatyam, DanceClasses, now = Now.UtcDateTime });
    }

    public Task DisposeAsync() => ExecuteAsync("DELETE FROM search.sitemap_category_localities");

    [Fact]
    public async Task Areas_are_named_in_Kannada_most_places_first_and_cached_for_an_hour()
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"{AreasOfBharatanatyam}?lang=kn");

        Assert.Equal("public, max-age=3600", response.Headers.CacheControl?.ToString());
        var body = await JsonOfAsync(response);
        // Equal counts by slug; a name the gazetteer has only in English stays English (D013); the unknown locality
        // and the other category's row are left out.
        Assert.Equal(
            [
                ("koramangala", "ಕೋರಮಂಗಲ", 9, 3), ("jayanagar", "ಜಯನಗರ", 4, 3),
                ("sidhartha-colony", "Sidhartha Colony", 4, 3),
            ],
            AreasOf(body));
        Assert.Equal("2026-12-14T06:30:00Z", body.GetProperty("refreshedAt").GetString());
    }

    [Theory]
    [InlineData("?lang=en")]
    [InlineData("")] // English when no language, or another one, is asked
    [InlineData("?lang=ta")]
    public async Task Areas_are_named_in_English_otherwise(string query)
    {
        await using var factory = CreateFactory(database);

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync($"{AreasOfBharatanatyam}{query}"));

        Assert.Equal(new[] { "Koramangala", "Jayanagar", "Sidhartha Colony" }, AreasOf(body).Select(area => area.Name));
    }

    [Fact]
    public async Task The_slug_matches_in_any_case()
    {
        await using var factory = CreateFactory(database);

        var body = await JsonOfAsync(
            await factory.CreateClient().GetAsync("/v1/sitemap/category-localities/Dance-Classes"));

        Assert.Equal([("koramangala", "Koramangala", 13, 3)], AreasOf(body));
    }

    [Theory]
    [InlineData("no-such-category")]
    [InlineData("bharatanatyam%0A")] // a line break: only a lookup key, never in SQL
    public async Task A_category_the_taxonomy_does_not_have_is_not_found(string slug)
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/sitemap/category-localities/{slug}");

        await AssertNotFoundAsync(response);
    }

    [Fact]
    public async Task A_hidden_category_is_not_found_though_it_has_rows()
    {
        await ExecuteAsync("UPDATE taxonomy.categories SET is_active = false WHERE id = @Bharatanatyam::uuid",
            new { Bharatanatyam });
        try
        {
            await using var factory = CreateFactory(database);

            await AssertNotFoundAsync(await factory.CreateClient().GetAsync(AreasOfBharatanatyam));
        }
        finally
        {
            await ExecuteAsync("UPDATE taxonomy.categories SET is_active = true WHERE id = @Bharatanatyam::uuid",
                new { Bharatanatyam });
        }
    }

    [Fact]
    public async Task A_shown_category_without_counted_areas_answers_an_empty_list()
    {
        await using var factory = CreateFactory(database);

        var body = await JsonOfAsync(
            await factory.CreateClient().GetAsync("/v1/sitemap/category-localities/kuchipudi"));

        Assert.Empty(body.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("refreshedAt").ValueKind);
    }

    private static async Task AssertNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.CacheControl);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("not_found", problem.GetProperty("code").GetString());
    }

    /// <summary>Each area's slug, name, count and how many fields it has (the answer is an allowlist).</summary>
    private static List<(string? Slug, string? Name, int Count, int Fields)> AreasOf(JsonElement body) =>
        body.GetProperty("items").EnumerateArray()
            .Select(item => (item.GetProperty("localitySlug").GetString(), item.GetProperty("localityName").GetString(),
                item.GetProperty("firstPartyCount").GetInt32(), item.EnumerateObject().Count()))
            .ToList();

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }
}
