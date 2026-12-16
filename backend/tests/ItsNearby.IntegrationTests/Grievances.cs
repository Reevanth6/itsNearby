using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>Raises and looks up grievances for a test (ST-080), as a guest from one IP or signed in.</summary>
internal static class Grievances
{
    public const string Path = "/v1/grievances";
    public const string StatusPath = "/v1/grievances/status";
    public const string Description = "The listing shows my home address, please remove it.";

    /// <summary>
    /// An IP no other test uses: a random /64 of the IPv6 documentation range, as guest limits count an IPv6 address
    /// by its /64. The IPv4 test ranges are shared with sign-in tests, whose per-IP limit these hosts' sign-ins used
    /// up (AuthChallengeTests failed in CI on 2026-12-16).
    /// </summary>
    public static IPAddress NewIp() =>
        IPAddress.Parse($"2001:db8:{Random.Shared.Next(0x10000):x}:{Random.Shared.Next(0x10000):x}::1");

    public static object Body(string? email = "me@example.com", string? phone = null,
        string description = Description) =>
        new { category = "PRIVACY", description, contactEmail = email, contactPhone = phone };

    public static Task<HttpResponseMessage> RaiseAsync(AuthTestHost host, object body, string? deviceId = null,
        string? key = null, string? accessToken = null)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Guid.NewGuid().ToString() };
        if (deviceId is not null) headers["X-Device-Id"] = deviceId;
        return host.SendSignedInAsync(HttpMethod.Post, Path, accessToken, body, headers);
    }

    public static async Task<string> TicketOfAsync(HttpResponseMessage created)
    {
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("ticketNumber").GetString()!;
    }

    public static Task<HttpResponseMessage> StatusAsync(AuthTestHost host, string? ticketNumber, string? contact,
        string? accessToken = null) =>
        host.SendSignedInAsync(HttpMethod.Post, StatusPath, accessToken, new { ticketNumber, contact });
}
