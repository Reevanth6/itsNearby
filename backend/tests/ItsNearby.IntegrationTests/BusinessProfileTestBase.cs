using System.Net;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the API-40.1 and API-40.4 tests share (ST-053 slice b0; design §17.2, §21.2), and those of the staff decisions
/// on a waiting name and a waiting link.
/// </summary>
public abstract class BusinessProfileTestBase(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    protected const string Businesses = "/v1/provider/businesses";

    protected static string BusinessPath(Guid businessId) => $"{Businesses}/{businessId}";

    private protected static Task<HttpResponseMessage> PatchAsync(ProviderApiTestHost host, string token,
        Guid businessId, int version, object body) =>
        host.SendAsync(HttpMethod.Patch, BusinessPath(businessId), token, body, IfMatch(version));

    private protected async Task<JsonElement> PatchOkAsync(ProviderApiTestHost host, string token, Guid businessId,
        object body) =>
        await OkAsync(await PatchAsync(host, token, businessId, await BusinessVersionAsync(businessId), body));

    private protected static async Task<List<JsonElement>> ListAsync(ProviderApiTestHost host, string token) =>
        (await OkAsync(await host.SendAsync(HttpMethod.Get, Businesses, token))).GetProperty("items")
        .EnumerateArray().ToList();

    protected static string[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString()!).ToArray();

    /// <summary>The business's audit rows of one action, oldest first, with the actor's role and the note.</summary>
    protected async Task<List<BusinessAuditRow>> BusinessAuditsAsync(Guid businessId, string action)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<BusinessAuditRow>("""
            SELECT category, target_type AS targetType, business_id AS businessId, actor_id AS actorId,
                   actor_role AS actorRole, reason_code AS reasonCode, reason_text AS reasonText, diff::text AS diff
            FROM admin.audit_events WHERE target_id = @businessId AND action = @action
            ORDER BY occurred_at, id
            """, new { businessId, action })).ToList();
    }

    /// <summary>Every item of a staff list, page by page.</summary>
    private protected static async Task<List<JsonElement>> AllStaffItemsAsync(ProviderApiTestHost host, string token,
        string list)
    {
        var items = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var path = cursor is null ? list : $"{list}?cursor={Uri.EscapeDataString(cursor)}";
            var page = await OkAsync(await host.SendAsync(HttpMethod.Get, path, token));
            items.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        return items;
    }

    protected static JsonElement ItemOf(IEnumerable<JsonElement> items, Guid businessId) =>
        Assert.Single(items, item => item.GetProperty("businessId").GetGuid() == businessId);

    protected async Task<string> PlumbingNameAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<string>("""
            SELECT name FROM taxonomy.category_translations WHERE category_id = @id::uuid AND locale = 'en'
            """, new { id = ProfileSeed.Plumbing });
    }

    protected static async Task<DecisionAnswer> DecidedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await ProviderApiTestHost.JsonAsync(response);
        return new DecisionAnswer(answer.GetProperty("businessId").GetGuid(),
            answer.GetProperty("version").GetInt32());
    }

    internal static Task LockBusinessAsync(NpgsqlConnection holder, NpgsqlTransaction holding, Guid businessId) =>
        holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @businessId FOR UPDATE", new { businessId },
            holding);

    protected sealed record DecisionAnswer(Guid BusinessId, int Version);

    protected sealed record BusinessAuditRow(string Category, string TargetType, Guid BusinessId, Guid ActorId,
        string? ActorRole, string? ReasonCode, string? ReasonText, string? Diff);
}
