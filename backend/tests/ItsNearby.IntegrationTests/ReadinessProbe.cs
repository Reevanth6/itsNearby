using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Reads <c>/health/ready</c> once the API has finished starting (ARC-09.3): until the search vocabulary is prepared
/// (ST-032) it answers 503 with status "starting", which is polled for up to 30 seconds.
/// </summary>
internal static class ReadinessProbe
{
    private static readonly TimeSpan StartupLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public static async Task<HttpResponseMessage> ReadyResponseAsync(HttpClient client)
    {
        var deadline = DateTimeOffset.UtcNow + StartupLimit;
        while (true)
        {
            var response = await client.GetAsync("/health/ready");
            if (response.StatusCode == HttpStatusCode.OK || DateTimeOffset.UtcNow > deadline) return response;
            using var starting = response;
            Assert.Equal("starting", (await starting.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status")
                .GetString());
            await Task.Delay(PollInterval);
        }
    }
}
