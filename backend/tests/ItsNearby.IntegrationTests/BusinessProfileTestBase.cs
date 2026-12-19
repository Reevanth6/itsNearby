using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>What the API-40.1 and API-40.4 tests share (ST-053 slice b0; design §17.2, §21.2).</summary>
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
}
