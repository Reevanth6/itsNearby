extern alias api;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiEntryPoint = api::Program;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ItsNearby.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class ApiDatabaseTests(PostgresFixture database)
{
    private const string PlumbingId = "0193b000-0000-7000-8000-000000000011";
    private const string HomeServicesId = "0193b000-0000-7000-8000-000000000001";

    [Fact]
    public async Task Readiness_reports_ready_with_the_applied_migration_count()
    {
        // ARC-09.3
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync("/health/ready");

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
    public async Task Top_level_categories_are_listed_in_sort_order_with_icons()
    {
        // API-20.6
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, "/v1/categories");

        Assert.Equal(["home-services", "electrical-hardware", "appliance-repair", "everyday-retail"],
            items.Select(item => item.GetProperty("slug").GetString()).Take(4));
        var homeServices = items.First();
        Assert.Equal("Home services", homeServices.GetProperty("name").GetString());
        Assert.True(homeServices.GetProperty("hasChildren").GetBoolean());
        Assert.Equal("/icons/home.svg", homeServices.GetProperty("iconUrl").GetString());
    }

    [Fact]
    public async Task Child_categories_are_listed_in_kannada_with_no_icon()
    {
        // API-20.6 with lang=kn
        await using var factory = CreateFactory();

        var items = await GetItemsAsync(factory, $"/v1/categories?parentId={HomeServicesId}&lang=kn");

        var plumbing = items.Single(item => item.GetProperty("id").GetString() == PlumbingId);
        Assert.Equal("ಕೊಳಾಯಿ", plumbing.GetProperty("name").GetString());
        Assert.False(plumbing.GetProperty("hasChildren").GetBoolean());
        Assert.Equal(JsonValueKind.Null, plumbing.GetProperty("iconUrl").ValueKind);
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

    private static async Task<List<JsonElement>> GetItemsAsync(DatabaseApiFactory factory, string path)
    {
        var response = await factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>Boots the real API against the test container. Disposed by each test (no leaked parent factory).</summary>
    private sealed class DatabaseApiFactory(string connectionString, IDictionary<string, string?>? settings)
        : WebApplicationFactory<ApiEntryPoint>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Staging");
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("Database:MigrateOnStartup", "false");
            foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
                builder.UseSetting(key, value);
        }
    }
}
