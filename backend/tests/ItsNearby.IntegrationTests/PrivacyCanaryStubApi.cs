using System.Net;
using System.Text;
using System.Text.Json;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The public API as the privacy canary sees it (<see cref="PrivacyCanaryJobTests"/>): clean answers for the seeded
/// branch unless a test sets another, and every request it got.
/// </summary>
internal sealed class PrivacyCanaryStubApi(Guid branchId) : HttpMessageHandler
{
    private int _refreshes;

    public static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public List<SeenRequest> Requests { get; } = [];

    public Dictionary<string, Func<HttpResponseMessage>> Answers { get; } = new()
    {
        ["/v1/branches/" + branchId] = () => Json(
            $$$"""{"id":"{{{branchId}}}","name":"Canary Bakery","serviceArea":{"summary":"Koramangala"}}"""),
        ["/v1/search"] = () => Json($$$"""
            {"location":{"lat":12.944,"lon":77.624},"results":[{"branchId":"{{{branchId}}}","coversYourArea":true}]}
            """),
        ["/v1/search/suggestions"] = () => Json("""
            {"suggestions":[{"text":"Bakery","kind":"CATEGORY","id":null,"locale":"en"}],"didYouMean":null}
            """)
    };

    public HttpStatusCode RefreshStatus { get; set; } = HttpStatusCode.OK;

    public string? RefreshAnswer { get; set; }

    public bool RefreshThrows { get; set; }

    public Func<Task<HttpResponseMessage>>? RefreshOverride { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath.Replace("/base", "", StringComparison.Ordinal);
        string? refreshToken = null;
        if (request.Content is not null)
        {
            using var sent = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            refreshToken = sent.RootElement.GetProperty("refreshToken").GetString();
        }
        Requests.Add(new SeenRequest(path, QueryOf(request.RequestUri),
            request.Headers.TryGetValues(PrivacyCanaryOptions.RequestKeyHeader, out var keys)
                ? keys.Single()
                : null,
            request.Headers.Authorization?.ToString(), refreshToken));
        if (path != "/v1/auth/token/refresh") return Answers[path]();
        if (RefreshThrows) throw new HttpRequestException("refused");
        if (RefreshOverride is { } answer) return await answer();
        _refreshes++;
        return new HttpResponseMessage(RefreshStatus)
        {
            Content = new StringContent(RefreshAnswer
                ?? $$"""{"accessToken":"access-{{_refreshes}}","refreshToken":"rotated-{{_refreshes}}"}""")
        };
    }

    private static Dictionary<string, string> QueryOf(Uri uri) => uri.Query.TrimStart('?')
        .Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('='))
        .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));

    public sealed record SeenRequest(string Path, Dictionary<string, string> Query, string? CanaryKey,
        string? Authorization, string? RefreshToken);
}

/// <summary>An answer sent in chunks: it declares no length.</summary>
internal sealed class UnsizedContent(string text) : HttpContent
{
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        stream.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
