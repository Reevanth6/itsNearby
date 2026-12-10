using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the ST-032 search API tests share: search documents written by the real indexer SQL from test facts
/// (DEC-018: the branch and offer sources come with ST-051 and ST-060), placed at distances east of Koramangala, and
/// the API over them. Each test empties the search tables first, so it sees only its own documents; the tests are in
/// the Postgres collection, so they run one at a time.
/// </summary>
public abstract class SearchApiTestBase(PostgresFixture database)
{
    protected const string Plumbing = "0193b000-0000-7000-8000-000000000011";
    protected const string Fans = "0193b000-0000-7000-8000-000000000021";

    /// <summary>Kirana and general store: stock is fresh for 2 days, not the default 72 hours (0015).</summary>
    protected const string Kirana = "0193b000-0000-7000-8000-000000000041";

    protected const string WhitefieldId = "0193a000-0000-7000-8000-000000000001";
    protected const string KoramangalaId = "0193a000-0000-7000-8000-000000000002";

    protected static readonly GeoPoint Origin = new(12.9352, 77.6245);

    private const double KilometresPerDegreeLatitude = 111.195;

    private readonly TestDocumentSource offers = new(DocKinds.Offer, "Test.OfferChanged");
    private readonly TestDocumentSource branches = new(DocKinds.Branch, "Test.BranchChanged");

    protected PostgresFixture Database => database;

    /// <summary>The API over the test database, with time for every search (<see cref="UnhurriedSearch"/>).</summary>
    private protected DatabaseApiFactory Api(params (string Key, string Value)[] settings) =>
        new(database.ConnectionString, UnhurriedSearch.Settings(settings));

    /// <summary>A point this far east of <paramref name="from"/> (default the origin), on PostGIS's sphere.</summary>
    protected static GeoPoint East(double kilometres, GeoPoint? from = null)
    {
        var start = from ?? Origin;
        var kilometresPerDegreeLongitude = KilometresPerDegreeLatitude * Math.Cos(start.Lat * Math.PI / 180);
        return new GeoPoint(start.Lat, start.Lon + (kilometres / kilometresPerDegreeLongitude));
    }

    /// <summary>
    /// A point this far from <paramref name="from"/> (default the origin) at this bearing (degrees clockwise from
    /// north), nearly flat.
    /// </summary>
    protected static GeoPoint Towards(double bearingDegrees, double kilometres, GeoPoint? from = null)
    {
        var start = from ?? Origin;
        var bearing = bearingDegrees * Math.PI / 180;
        var kilometresPerDegreeLongitude = KilometresPerDegreeLatitude * Math.Cos(start.Lat * Math.PI / 180);
        return new GeoPoint(start.Lat + (kilometres * Math.Cos(bearing) / KilometresPerDegreeLatitude),
            start.Lon + (kilometres * Math.Sin(bearing) / kilometresPerDegreeLongitude));
    }

    /// <summary>A square coverage polygon (GeoJSON) of this side centred on a point.</summary>
    protected static string SquareAround(GeoPoint centre, double sideKm)
    {
        var halfLat = sideKm / 2 / KilometresPerDegreeLatitude;
        var halfLon = sideKm / 2 / (KilometresPerDegreeLatitude * Math.Cos(centre.Lat * Math.PI / 180));
        string Corner(double lat, double lon) => string.Create(CultureInfo.InvariantCulture, $"[{lon},{lat}]");
        var corners = string.Join(",", Corner(centre.Lat - halfLat, centre.Lon - halfLon),
            Corner(centre.Lat - halfLat, centre.Lon + halfLon), Corner(centre.Lat + halfLat, centre.Lon + halfLon),
            Corner(centre.Lat + halfLat, centre.Lon - halfLon), Corner(centre.Lat - halfLat, centre.Lon - halfLon));
        return $$"""{"type":"Polygon","coordinates":[[{{corners}}]]}""";
    }

    protected static SearchDocumentFacts OfferAt(double kilometresEast, string title = "Havells ceiling fan",
        string categoryId = Fans) => new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = Guid.CreateVersion7(),
            BusinessId = Guid.CreateVersion7(),
            CategoryIds = [Guid.Parse(categoryId)],
            RegionCode = "BLR",
            LocationType = "STOREFRONT",
            PublicPoint = East(kilometresEast),
            Title = title,
            IsVerifiedProvider = false,
            ManagementStatus = "MANAGED",
            OperationalStatus = "ACTIVE",
            IsPublished = true,
            SourceVersion = 1
        };

    /// <summary>A branch document: its id is the branch's.</summary>
    protected static SearchDocumentFacts BranchAt(double kilometresEast, string title, string categoryId)
    {
        var branch = OfferAt(kilometresEast, title, categoryId);
        return branch with { Id = branch.BranchId };
    }

    /// <summary>Empties the search tables and writes these documents with the indexer's SQL.</summary>
    protected async Task SeedAsync(IReadOnlyList<SearchDocumentFacts> offerFacts,
        IReadOnlyList<SearchDocumentFacts>? branchFacts = null)
    {
        await ExecuteAsync("DELETE FROM search.search_documents; DELETE FROM search.search_index_state;");
        foreach (var facts in offerFacts) offers.Put(facts);
        foreach (var facts in branchFacts ?? []) branches.Put(facts);
        var documents = offerFacts.Select(facts => new SearchDocumentKey(DocKinds.Offer, facts.Id))
            .Concat((branchFacts ?? []).Select(facts => new SearchDocumentKey(DocKinds.Branch, facts.Id))).ToList();
        var writer = new SearchDocumentWriter([offers, branches]);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await writer.ReindexAsync(documents, eventId: null, new IndexingTransaction(connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>A plan from the origin with nothing to match: every document in reach does.</summary>
    private protected static SearchPlan PlanOfOnlyAPlace() => new()
    {
        OriginLat = Origin.Lat,
        OriginLon = Origin.Lon,
        Keywords = [],
        TypedKeywords = [],
        Categories = [],
        FilterCategoryIds = [],
        Filters = new SearchFilters(),
        StockWindows = new Dictionary<Guid, TimeSpan>(),
        DefaultStockWindow = TimeSpan.FromHours(72),
        Now = DateTimeOffset.UtcNow
    };

    private protected Task<ISearchDocumentReader> OpenReaderAsync(SearchPlan plan, SearchOptions options) =>
        new PostgresSearchDocumentStore(new NpgsqlConnectionFactory(database.DataSource), options)
            .OpenAsync(plan, CancellationToken.None);

    /// <summary>Whitefield's centre in the migrated gazetteer.</summary>
    protected async Task<GeoPoint> WhitefieldCentreAsync()
    {
        var centre = (await QueryAsync<(double Lat, double Lon)>(
            "SELECT ST_Y(centroid::geometry), ST_X(centroid::geometry) FROM taxonomy.localities WHERE id = @id::uuid",
            new { id = WhitefieldId })).Single();
        return new GeoPoint(centre.Lat, centre.Lon);
    }

    protected async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    protected async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    /// <summary>A search from the origin, with these extra parameters.</summary>
    protected static string Near(string query, string extra = "") =>
        string.Create(CultureInfo.InvariantCulture,
            $"/v1/search?q={Uri.EscapeDataString(query)}&lat={Origin.Lat}&lon={Origin.Lon}{extra}");

    protected static async Task<JsonElement> SearchAsync(HttpClient client, string url) =>
        await JsonResponses.JsonOfAsync(await client.GetAsync(url));

    protected static List<JsonElement> ResultsOf(JsonElement response) =>
        response.GetProperty("results").EnumerateArray().ToList();

    protected static List<string?> KindsOf(JsonElement response) =>
        ResultsOf(response).Select(card => card.GetProperty("resultKind").GetString()).ToList();

    /// <summary>The offer id of each offer card, the branch id of the others.</summary>
    protected static List<Guid> IdsOf(JsonElement response) =>
        ResultsOf(response).Select(card => card.TryGetProperty("offerId", out var offerId)
            ? offerId.GetGuid()
            : card.GetProperty("branchId").GetGuid()).ToList();

    protected static async Task<JsonElement> ProblemOfAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
