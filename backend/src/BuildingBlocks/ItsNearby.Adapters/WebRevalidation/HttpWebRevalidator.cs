using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItsNearby.Adapters.Resilience;
using ItsNearby.SharedKernel;

namespace ItsNearby.Adapters.WebRevalidation;

/// <summary>
/// <see cref="IWebRevalidator"/> over the web's <c>POST /api/revalidate</c> (ST-051 design §22). Calls go through
/// <see cref="ExternalCall"/>: a deadline per attempt, retries on a timeout, a lost connection, a 5xx or a 429, a
/// circuit breaker and <c>external_calls_total</c> (ARC-06). A 401 or 400 is about this request, so it fails at once
/// and leaves the circuit alone. The secret goes only in the Authorization header, never in the URL (S-8).
/// </summary>
public sealed class HttpWebRevalidator(IHttpClientFactory httpClients, WebRevalidationOptions options, IClock clock)
    : IWebRevalidator
{
    private readonly ExternalCall calls = new(WebRevalidationOptions.AdapterName, options.Calls, clock);
    private readonly Uri routeUri = options.RouteUri;

    public Task RevalidateBranchAsync(Guid branchId, CancellationToken ct) =>
        calls.RunAsync(attemptCt => PostAsync(branchId, attemptCt), ct);

    private async Task<bool> PostAsync(Guid branchId, CancellationToken ct)
    {
        using var http = httpClients.CreateClient(WebRevalidationOptions.HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, routeUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Secret);
        request.Content = JsonContent.Create(new RevalidationRequest(branchId));
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return true; // ExternalCall.RunAsync needs a result; the 204 carries none.
    }

    private sealed record RevalidationRequest(Guid BranchId);
}
