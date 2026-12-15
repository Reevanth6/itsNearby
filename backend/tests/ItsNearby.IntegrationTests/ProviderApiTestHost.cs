using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050: a signed-in provider's calls (API-40.x). Each <see cref="SignInAsync"/> is a new user with the consents
/// the gate needs, so tests never share a caller.
/// </summary>
internal sealed class ProviderApiTestHost(PostgresFixture database,
    IReadOnlyDictionary<string, string?>? settings = null) : IAsyncDisposable
{
    // Each test signs several users in; lift the guest bucket for these tests only.
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["RateLimiting:Guest:BurstRequests"] = "500"
    };

    public AuthTestHost Auth { get; } = new(database,
        settings: settings is null ? Settings : Settings.Concat(settings).ToDictionary());

    /// <summary>A new signed-in user with current consents; returns their access token.</summary>
    public async Task<string> SignInAsync() =>
        AuthTestHost.AccessTokenOf(await Auth.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken,
        object? body = null, IReadOnlyDictionary<string, string>? headers = null) =>
        Auth.SendSignedInAsync(method, path, accessToken, body, headers);

    /// <summary>A POST with a fresh Idempotency-Key (API-03).</summary>
    public Task<HttpResponseMessage> PostAsync(string path, string accessToken, object? body = null) =>
        SendAsync(HttpMethod.Post, path, accessToken, body,
            new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });

    /// <summary>A draft business; returns its id.</summary>
    public async Task<string> CreateDraftAsync(string accessToken, string displayName = "Meera Tailoring Works")
    {
        var response = await PostAsync("/v1/provider/businesses", accessToken,
            new { displayName, primaryCategoryId = ProfileSeed.Plumbing, acknowledgeDuplicates = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>A DRAFT claim on a business; returns the answer.</summary>
    public Task<HttpResponseMessage> ClaimAsync(string accessToken, string businessId, string claimType) =>
        PostAsync("/v1/provider/claims", accessToken, new { claimType, businessId, relationship = "OWNER" });

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        await AuthTestHost.ReadJsonAsync(response);

    public ValueTask DisposeAsync() => Auth.DisposeAsync();
}
