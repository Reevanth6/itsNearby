extern alias api;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using ApiEntryPoint = api::Program;

namespace ItsNearby.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class ApiDatabaseTests(PostgresFixture database)
{
    private const string PlumbingId = "0193b000-0000-7000-8000-000000000011";
    private const string DanceId = "0193b000-0000-7000-8000-000000005001";
    private const string BharatanatyamId = "0193b000-0000-7000-8000-000000005002";

    [Fact]
    public async Task Readiness_reports_ready_with_the_applied_migration_count()
    {
        // ARC-09.3. Ready once the search vocabulary is prepared too (ST-032), a moment after startup.
        await using var factory = CreateFactory();

        var response = await SearchFilterTests.ReadyResponseAsync(factory.CreateClient());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJsonAsync(response);
        Assert.Equal("ready", body.GetProperty("status").GetString());
        Assert.Equal(Directory.GetFiles(PostgresFixture.MigrationsDirectory, "*.sql").Length,
            body.GetProperty("migrations").GetInt32());
    }

    [Fact]
    public async Task Startup_migration_succeeds_against_an_up_to_date_database()
    {
        await using var factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Database:MigrateOnStartup"] = "true",
            ["Database:MigrationsPath"] = PostgresFixture.MigrationsDirectory
        });

        var response = await factory.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Top_level_categories_are_listed_in_catalog_order_with_icons()
    {
        // API-20.6. The catalog (ST-023) has no icons yet, so Plumbing gets one for this test.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await SetIconKeyAsync(connection, PlumbingId, "tap");
        try
        {
            await using var factory = CreateFactory();

            var items = await GetItemsAsync(factory, "/v1/categories");

            // Roots of every cluster, in cluster order: 08 §3.1 home services first, 3.25 finance last.
            Assert.Equal(["plumbing", "electrician", "carpentry"],
                items.Select(item => item.GetProperty("slug").GetString()).Take(3));
            Assert.Equal("gold-loan", items[^1].GetProperty("slug").GetString());
            var plumbing = items.First();
            Assert.Equal("Plumbing", plumbing.GetProperty("name").GetString());
            Assert.False(plumbing.GetProperty("hasChildren").GetBoolean());
            Assert.Equal("/icons/tap.svg", plumbing.GetProperty("iconUrl").GetString());
        }
        finally
        {
            await SetIconKeyAsync(connection, PlumbingId, null);
        }
    }

    [Fact]
    public async Task Child_categories_are_listed_in_kannada_with_no_icon()
    {
        // API-20.6 with lang=kn
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, $"/v1/categories?parentId={DanceId}&lang=kn");

        Assert.Equal(11, items.Count); // the dance forms of 08 §3.5
        var bharatanatyam = items.First();
        Assert.Equal(BharatanatyamId, bharatanatyam.GetProperty("id").GetString());
        Assert.Equal("ಭರತನಾಟ್ಯ", bharatanatyam.GetProperty("name").GetString());
        Assert.False(bharatanatyam.GetProperty("hasChildren").GetBoolean());
        Assert.Equal(JsonValueKind.Null, bharatanatyam.GetProperty("iconUrl").ValueKind);
    }

    [Theory]
    [InlineData("kormangala", "Koramangala")]   // alias / misspelling (LOC-01)
    [InlineData("Jayanagar", "Jayanagar")]
    public async Task Localities_match_names_and_aliases(string query, string expectedName)
    {
        // API-20.7
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, $"/v1/localities?q={Uri.EscapeDataString(query)}");

        var first = items.First();
        Assert.Equal(expectedName, first.GetProperty("name").GetString());
        Assert.InRange(first.GetProperty("centroid").GetProperty("lat").GetDouble(), 12.7, 13.25);
        Assert.InRange(first.GetProperty("centroid").GetProperty("lon").GetDouble(), 77.3, 77.9);
    }

    [Fact]
    public async Task Localities_are_returned_in_kannada_when_requested()
    {
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, "/v1/localities?q=jayanagar&lang=kn");

        Assert.Equal("ಜಯನಗರ", items.First().GetProperty("name").GetString());
    }

    [Fact]
    public async Task Empty_locality_query_lists_localities_up_to_the_limit()
    {
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, "/v1/localities");

        Assert.InRange(items.Count, 1, 20);
    }

    private DatabaseApiFactory CreateFactory(IDictionary<string, string?>? settings = null) =>
        new(database.ConnectionString, settings);

    private static Task SetIconKeyAsync(System.Data.Common.DbConnection connection, string id, string? iconKey) =>
        connection.ExecuteAsync("UPDATE taxonomy.categories SET icon_key = @iconKey WHERE id = @id::uuid",
            new { id, iconKey });

    private static async Task<List<JsonElement>> GetItemsAsync(DatabaseApiFactory factory, string path)
    {
        var response = await factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
