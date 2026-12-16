using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 3: what the service-area tests share (API-40.8). Koramangala is centred at 12.9352, 77.6245 and has no
/// boundary (DEC-014); the BLR region's western edge runs near 77.38 at latitude 12.95.
/// </summary>
public abstract class BranchServiceAreaTestBase(PostgresFixture database) : BranchApiTestBase(database)
{
    protected const string Jayanagar = "0193a000-0000-7000-8000-000000000003";
    protected static readonly (double Lat, double Lon) NearTheWesternEdge = (12.955, 77.39);
    protected static readonly (double Lat, double Lon) KoramangalaCentre = (12.9352, 77.6245);

    protected static object Radius(double radiusKm) => new { kind = "RADIUS", radiusKm };

    protected static object Areas(params object[] areas) => new { areas };

    /// <summary>A GeoJSON square of the given side, near enough for a city (1° of latitude is 110.6 km).</summary>
    protected static object Square((double Lat, double Lon) centre, double sideKm)
    {
        var halfLat = sideKm / 2 / 110.574;
        var halfLon = sideKm / 2 / (111.320 * Math.Cos(centre.Lat * Math.PI / 180));
        double[][] ring =
        [
            [centre.Lon - halfLon, centre.Lat - halfLat], [centre.Lon + halfLon, centre.Lat - halfLat],
            [centre.Lon + halfLon, centre.Lat + halfLat], [centre.Lon - halfLon, centre.Lat + halfLat],
            [centre.Lon - halfLon, centre.Lat - halfLat]
        ];
        return new { kind = "POLYGON", polygon = new { type = "Polygon", coordinates = new[] { ring } } };
    }

    private protected async Task<(ProviderApiTestHost Host, string Owner, JsonElement Branch)> HybridAsync()
    {
        var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner,
            Hybrid(businessId, Gps(AtTheShop))));
        return (host, owner, branch);
    }

    private protected async Task<(ProviderApiTestHost Host, string Owner, JsonElement Branch)> ServiceProviderAsync()
    {
        var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        return (host, owner, branch);
    }

    private protected static async Task<JsonElement> SetAsync(ProviderApiTestHost host, string owner,
        JsonElement branch, object body)
    {
        var response = await PutAsync(host, owner, branch, "service-areas", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    protected async Task<(double Lat, double Lon, int RadiusM)> RadiusCentreAsync(JsonElement branch)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var centre = await connection.QuerySingleAsync<(double, double, int)>("""
            SELECT ST_Y(center_generalized::geometry), ST_X(center_generalized::geometry), radius_m
            FROM provider.service_areas WHERE branch_id = @id AND kind = 'RADIUS'
            """, new { id = branch.GetProperty("id").GetGuid() });
        return centre;
    }
}
