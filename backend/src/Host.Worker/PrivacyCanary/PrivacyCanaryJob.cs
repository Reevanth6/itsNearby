using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Worker.PrivacyCanary;

/// <summary>
/// The privacy canary (ST-082 design §7, §11; LEG-03, T-11): every 10 minutes it reads the seeded SERVICE_AREA_ONLY
/// branch through the public base URL, as a user would (the guest profile, a search started near it, suggestions, and
/// the signed-in profile through the seeded account), and counts a hit when an answer holds the marker, a coordinate
/// within 200 m of the private point or a distance to the branch. A refusal, a 5xx, a timeout, an answer that isn't
/// JSON or one without what the check reads (the branch absent from its profile or the search, security review S-22)
/// is a canary error, never "no leak". It logs only the surface and the result, never an answer, a URL or the marker;
/// its HTTP client logs nothing. Off unless <c>PrivacyCanary:BaseUrl</c> is configured.
/// </summary>
public sealed class PrivacyCanaryJob(IHttpClientFactory clients, PrivacyCanaryOptions options,
    PrivacyCanaryMetrics metrics, ILogger<PrivacyCanaryJob> logger, CanaryAccountSession? account = null)
    : IJobHandler
{
    public const string JobTypeName = "platform.privacy-canary";
    public const string HttpClientName = "privacy-canary";

    /// <summary>Design §7: every 10 minutes; "no successful run in 30 min" is the P2 alert.</summary>
    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromMinutes(10));

    /// <summary>
    /// An answer longer than this is not read: no public answer is near it. Counted as the bytes arrive, so an answer
    /// that declares no length is bounded too; the refresh answer, which the client reads whole, by the client's
    /// buffer limit (architect review of slice 3, security review S-25).
    /// </summary>
    public const int MaxAnswerBytes = 1_048_576;

    private const int ReadPieceBytes = 16 * 1024;

    private const double MetersPerDegreeOfLatitude = 111_320;

    private readonly CanaryProbeOptions _probe = options.Probe!;
    private readonly CanaryResponseScanner _scanner = new(options.Marker, options.Probe!);

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var client = clients.CreateClient(HttpClientName);
        var results = new List<string>
        {
            await CheckAsync(client, CanarySurfaces.Profile, ProfilePath(), accessToken: null, ct),
            await CheckAsync(client, CanarySurfaces.Search, SearchPath(), accessToken: null, ct),
            await CheckAsync(client, CanarySurfaces.Suggestions, SuggestionsPath(), accessToken: null, ct)
        };
        if (account is not null) results.Add(await CheckSignedInAsync(client, account, ct));
        var outcome = results.Contains(CanaryRunOutcomes.Hit) ? CanaryRunOutcomes.Hit
            : results.Contains(CanaryRunOutcomes.Error) ? CanaryRunOutcomes.Error : CanaryRunOutcomes.Clean;
        metrics.RecordRun(outcome);
        logger.LogInformation("Privacy canary run ended {Outcome}", outcome);
    }

    private async Task<string> CheckSignedInAsync(HttpClient client, CanaryAccountSession session,
        CancellationToken ct)
    {
        string? accessToken;
        try
        {
            accessToken = await session.AccessTokenAsync(client, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            return Error(CanarySurfaces.SignedInProfile, $"refresh failed ({exception.GetType().Name})");
        }
        return accessToken is null
            ? Error(CanarySurfaces.SignedInProfile, "no session (seed the canary account again if this repeats)")
            : await CheckAsync(client, CanarySurfaces.SignedInProfile, ProfilePath(), accessToken, ct);
    }

    /// <summary>One surface: hit, clean or error; never throws but on shutdown.</summary>
    private async Task<string> CheckAsync(HttpClient client, string surface, string path, string? accessToken,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                return Error(surface, $"status {(int)response.StatusCode}");
            if (await ReadAnswerAsync(response.Content, ct) is not { } answer) return Error(surface, "answer too long");
            return _scanner.Scan(answer, AnswerOn(surface)) switch
            {
                CanaryScanResult.Hit => Hit(surface),
                CanaryScanResult.NotJson => Error(surface, "answer is not JSON"),
                CanaryScanResult.SubjectMissing => Error(surface, surface == CanarySurfaces.Suggestions
                    ? "answer holds no suggestions list" : "branch not in answer"),
                _ => CanaryRunOutcomes.Clean
            };
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // The type only: an exception's text can hold the URL.
            return Error(surface, exception is TaskCanceledException ? "timed out" : exception.GetType().Name);
        }
    }

    /// <summary>The answer's text, or null once more than <see cref="MaxAnswerBytes"/> have arrived.</summary>
    private static async Task<string?> ReadAnswerAsync(HttpContent content, CancellationToken ct)
    {
        await using var answer = await content.ReadAsStreamAsync(ct);
        using var text = new MemoryStream();
        var piece = new byte[ReadPieceBytes];
        int read;
        while ((read = await answer.ReadAsync(piece, ct)) > 0)
        {
            if (text.Length + read > MaxAnswerBytes) return null;
            text.Write(piece, 0, read);
        }
        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    private static CanaryAnswer AnswerOn(string surface) => surface switch
    {
        CanarySurfaces.Search => CanaryAnswer.Search,
        CanarySurfaces.Suggestions => CanaryAnswer.Suggestions,
        _ => CanaryAnswer.Profile
    };

    private string Hit(string surface)
    {
        metrics.RecordHit(surface);
        logger.LogCritical("Privacy canary hit on {Surface}: start the data breach runbook at step 1", surface);
        return CanaryRunOutcomes.Hit;
    }

    private string Error(string surface, string reason)
    {
        metrics.RecordError(surface);
        logger.LogWarning("Privacy canary got no usable answer on {Surface}: {Reason}", surface, reason);
        return CanaryRunOutcomes.Error;
    }

    private string ProfilePath() => $"v1/branches/{_probe.BranchId:D}";

    /// <summary>Starts north of the private point by the configured offset, outside the hit radius.</summary>
    private string SearchPath()
    {
        var latitude = _probe.PrivateLatitude + _probe.SearchOffsetMeters / MetersPerDegreeOfLatitude;
        return $"v1/search?q={Uri.EscapeDataString(_probe.SearchText)}" +
               $"&lat={latitude.ToString("F6", CultureInfo.InvariantCulture)}" +
               $"&lon={_probe.PrivateLongitude.ToString("F6", CultureInfo.InvariantCulture)}&lang=en";
    }

    private string SuggestionsPath() => $"v1/search/suggestions?q={Uri.EscapeDataString(_probe.SearchText)}&lang=en";

    /// <summary>
    /// Registers the job when the canary's probe is configured: a client with the base URL, the request key header
    /// and a deadline, which logs nothing (its default logs carry the URL); the signed-in check when a seed token is
    /// configured.
    /// </summary>
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        if (PrivacyCanaryOptions.From(configuration) is not { Probe: { } probe } options) return;
        services.AddHttpClient(HttpClientName, client =>
        {
            client.BaseAddress = probe.BaseUrl.AbsoluteUri.EndsWith('/')
                ? probe.BaseUrl : new Uri(probe.BaseUrl.AbsoluteUri + "/");
            client.Timeout = TimeSpan.FromSeconds(probe.RequestTimeoutSeconds);
            client.MaxResponseContentBufferSize = MaxAnswerBytes;
            client.DefaultRequestHeaders.Add(PrivacyCanaryOptions.RequestKeyHeader, options.RequestKey);
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }).RemoveAllLoggers();
        if (probe.AccountRefreshToken is not null)
            services.AddFieldEncryptor(configuration).AddSingleton(probe).AddSingleton<CanaryAccountSession>();
        services.AddSingleton<IJobHandler, PrivacyCanaryJob>().AddSingleton(Schedule);
    }
}
