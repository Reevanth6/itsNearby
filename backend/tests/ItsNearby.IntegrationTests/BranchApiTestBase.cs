using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051: what the branch API tests share (API-40.6 to API-40.9). Koramangala (seeded, no boundary yet:
/// DEC-014) is centred at 12.9352, 77.6245. The geocoder is a <see cref="SettableGeocoder"/>, so each test says what
/// the server's own geocode of an address finds.
/// </summary>
public abstract class BranchApiTestBase(PostgresFixture database)
{
    protected PostgresFixture Database => database;

    protected const string Branches = "/v1/provider/branches";
    protected static readonly (double Lat, double Lon) AtTheShop = (12.9355, 77.6248);
    protected static readonly (double Lat, double Lon) TwoKilometresNorth = (12.9535, 77.6248);
    protected static readonly (double Lat, double Lon) Mumbai = (19.0760, 72.8777);

    protected SettableGeocoder Geocoder { get; } = new();

    private protected ProviderApiTestHost Host(IReadOnlyDictionary<string, string?>? settings = null) =>
        new(database, settings, new TestHostOverrides(Geocoder: Geocoder));

    protected static object Gps((double Lat, double Lon) point, int accuracyM = 15,
        string addressText = "12, 80 Feet Road") =>
        new { addressText, source = "OWNER_GPS", lat = point.Lat, lon = point.Lon, accuracyM };

    protected static object AddressOnly(string addressText = "12, 80 Feet Road") =>
        new { addressText, source = "GEOCODED_ADDRESS" };

    protected static object Storefront(string businessId, object publicLocation, string name = "Meera Tailoring") =>
        new
        {
            businessId,
            name,
            locationType = "STOREFRONT",
            publicLocation,
            localityId = Koramangala,
            pincode = "560034"
        };

    protected static object Hybrid(string businessId, object publicLocation) => new
    {
        businessId,
        name = "Ravi Plumbing and Sanitary",
        locationType = "HYBRID",
        publicLocation,
        localityId = Koramangala,
        pincode = "560034"
    };

    protected static object ServiceArea(string businessId, object privateAddress, string? localityId = Koramangala) =>
        new { businessId, name = "Ravi Plumbing", locationType = "SERVICE_AREA_ONLY", privateAddress, localityId };

    protected static object Home(double? lat = null, double? lon = null) => new
    {
        line1 = "4, 2nd Cross",
        line2 = "Koramangala 4th Block",
        landmark = "Near the temple",
        pincode = "560034",
        lat,
        lon
    };

    protected static async Task<JsonElement> CreatedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    protected static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ProviderApiTestHost.JsonAsync(response)).GetProperty("code").GetString());
    }

    private protected static Task<HttpResponseMessage> PatchAsync(ProviderApiTestHost host, string token,
        JsonElement branch, object body) =>
        host.SendAsync(HttpMethod.Patch, $"{Branches}/{branch.GetProperty("id").GetString()}", token, body,
            new Dictionary<string, string> { ["If-Match"] = $"\"{branch.GetProperty("version").GetInt32()}\"" });

    /// <summary>A PUT of one of the branch's sets (service-areas, contacts) at the version it was read.</summary>
    private protected static Task<HttpResponseMessage> PutAsync(ProviderApiTestHost host, string token,
        JsonElement branch, string set, object body) =>
        host.SendAsync(HttpMethod.Put, $"{Branches}/{branch.GetProperty("id").GetString()}/{set}", token, body,
            new Dictionary<string, string> { ["If-Match"] = $"\"{branch.GetProperty("version").GetInt32()}\"" });

    private protected static async Task<JsonElement> PatchedAsync(ProviderApiTestHost host, string token,
        JsonElement branch, object body)
    {
        var response = await PatchAsync(host, token, branch, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    protected static string? ReviewReasonOf(JsonElement branch) =>
        branch.GetProperty("locationReview").ValueKind == JsonValueKind.Null
            ? null
            : branch.GetProperty("locationReview").GetProperty("reason").GetString();

    protected static (double Lat, double Lon) PointOf(JsonElement location) =>
        (location.GetProperty("lat").GetDouble(), location.GetProperty("lon").GetDouble());

    private protected static async Task<JsonElement> ReadAsync(ProviderApiTestHost host, string token, Guid branchId) =>
        await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, $"{Branches}/{branchId}", token));

    protected async Task SetStatusAsync(Guid branchId, string status)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE provider.branches SET status = @status WHERE id = @branchId",
            new { status, branchId });
    }

    protected async Task<IEnumerable<LocationChange>> ChangesAsync(Guid branchId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QueryAsync<LocationChange>("""
            SELECT review_reason AS reviewReason, moved_m AS movedM FROM provider.branch_location_changes
            WHERE branch_id = @branchId
            """, new { branchId });
    }

    /// <summary>The ops SQL step that grants a role until invitations exist (developer notes, ST-102).</summary>
    protected async Task GrantAsync(Guid userId, string role, string businessId, Guid? branchId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, branch_id, granted_reason)
            VALUES (@id, @userId, @role, @businessId::uuid, @branchId, 'integration test')
            """, new { id = Guid.CreateVersion7(), userId, role, businessId, branchId });
    }

    protected sealed record LocationChange(string? ReviewReason, int? MovedM);

    /// <summary>The server's geocoder, as each test sets it: a point, nothing found, or down.</summary>
    protected sealed class SettableGeocoder : IGeocoder
    {
        public (double Lat, double Lon)? Answer { get; set; }
        public bool IsDown { get; set; }
        public List<string> Texts { get; } = [];

        public Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct)
        {
            lock (Texts) Texts.Add(text);
            if (IsDown) throw new HttpRequestException("The geocoder is down.");
            IReadOnlyList<GeocodeResult> results = Answer is { } point
                ? [new GeocodeResult(null, text, point.Lat, point.Lon, 0.9)]
                : [];
            return Task.FromResult(results);
        }
    }
}
