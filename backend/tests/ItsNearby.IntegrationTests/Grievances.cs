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

    private static int _nextIp;

    /// <summary>An IP no other test uses (TEST-NET-2), so per-IP limits never collide.</summary>
    public static IPAddress NewIp() => IPAddress.Parse($"198.51.100.{Interlocked.Increment(ref _nextIp) % 250 + 1}");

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
