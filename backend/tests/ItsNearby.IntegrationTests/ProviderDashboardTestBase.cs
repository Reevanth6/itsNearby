using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a1: what the dashboard's read tests share (API-40.6b, API-40.7's schedule, the public preview; design
/// §14). Hours, special hours and live status have no write endpoint until slice a2, so these tests insert the rows,
/// as ST-040's and ST-051's tests do. The publication base hides each test's businesses and removes their search rows
/// when the test ends.
/// </summary>
public abstract class ProviderDashboardTestBase(PostgresFixture database) : BranchPublicationTestBase(database)
{
    protected static string ListPath(Guid businessId) => $"/v1/provider/businesses/{businessId}/branches";

    protected static string PreviewPath(Guid branchId) => $"{Branches}/{branchId}/public-preview";

    private protected static async Task<JsonElement> OkJsonAsync(ProviderApiTestHost host, string token, string path)
    {
        var response = await host.SendAsync(HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>API-40.6b's items, as <paramref name="token"/> sees them.</summary>
    private protected static async Task<List<JsonElement>> ListAsync(ProviderApiTestHost host, string token,
        Guid businessId, string query = "") =>
        (await OkJsonAsync(host, token, ListPath(businessId) + query)).GetProperty("items").EnumerateArray().ToList();

    /// <summary>A second branch of the business: a storefront at the shop, made by <paramref name="token"/>.</summary>
    private protected async Task<Guid> StorefrontOfAsync(ProviderApiTestHost host, string token, Guid businessId,
        string name = "Meera Tailoring")
    {
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, token,
            Storefront(businessId.ToString(), Gps(AtTheShop), name)));
        return branch.GetProperty("id").GetGuid();
    }

    /// <summary>D037: a live status shows only for a business someone manages, as a claim approval leaves it.</summary>
    protected Task SetManagementAsync(Guid businessId, string managementStatus) =>
        ExecuteAsync($"UPDATE provider.businesses SET management_status = '{managementStatus}' WHERE id = @id",
            businessId);

    /// <summary>
    /// A live status set <paramref name="setMinutesAgo"/> ago, ending <paramref name="endsInMinutes"/> from now.
    /// </summary>
    protected async Task SetLiveStatusAsync(Guid branchId, string status, int setMinutesAgo, int endsInMinutes)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at, note)
            VALUES (@branchId, @status, @branchId, now() - make_interval(mins => @setMinutesAgo),
                    now() + make_interval(mins => @endsInMinutes), 'Call 9845012345 for the back door')
            ON CONFLICT (branch_id) DO UPDATE
            SET status = excluded.status, set_at = excluded.set_at, expires_at = excluded.expires_at
            """, new { branchId, status, setMinutesAgo, endsInMinutes });
    }

    protected async Task AddHoursAsync(Guid branchId, string scheduleKind, int dayOfWeek, string opensAt,
        string closesAt)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at)
            VALUES (@id, @branchId, @scheduleKind, @dayOfWeek, @opensAt::time, @closesAt::time)
            """, new { id = Guid.CreateVersion7(), branchId, scheduleKind, dayOfWeek, opensAt, closesAt });
    }

    protected async Task<Guid> AddSpecialHoursAsync(Guid branchId, DateOnly from, DateOnly to, string kind,
        string? note = null)
    {
        var id = Guid.CreateVersion7();
        var times = kind == "CLOSED" ? (Opens: null, Closes: null) : (Opens: "10:00", Closes: "14:00");
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, opens_at, closes_at,
              note)
            VALUES (@id, @branchId, @from::date, @to::date, @kind, @opens::time, @closes::time, @note)
            """, new
        {
            id, branchId, from = from.ToString("yyyy-MM-dd"), to = to.ToString("yyyy-MM-dd"), kind,
            opens = times.Opens, closes = times.Closes, note
        });
        return id;
    }

    /// <summary>Today in Asia/Kolkata by the host's clock (03 §2: business-local dates).</summary>
    private protected static DateOnly TodayOf(ProviderApiTestHost host) =>
        DateOnly.FromDateTime(host.Auth.Clock.UtcNow.UtcDateTime.AddHours(5.5));

    private protected static async Task AssertNotFoundAsync(HttpResponseMessage response, string detail)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal(("not_found", detail),
            (problem.GetProperty("code").GetString(), problem.GetProperty("detail").GetString()));
    }

    protected static List<string> NamesOf(JsonElement element) =>
        element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToList();
}
