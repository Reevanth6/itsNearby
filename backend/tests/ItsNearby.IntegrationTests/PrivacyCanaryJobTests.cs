using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.UnitTests;
using ItsNearby.Worker.PrivacyCanary;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-082 slice 3 (design §11, §13; LEG-03, T-11): the privacy canary job reads the seeded branch's guest profile,
/// a search near it, suggestions and the signed-in profile through the public base URL (a stub here), counts hits,
/// clean runs and errors, never logs the marker, an answer or a URL, and keeps the canary account's rotating refresh
/// token encrypted in the database (migration 0054).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PrivacyCanaryJobTests(PostgresFixture database) : IAsyncLifetime, IDisposable
{
    private const string Marker = "cnry-7Rk2Wq9Lm4Xz8Pv3Ts6Hd1Jb";
    private const string RequestKey = "integration-test-canary-request-key-0123456789";
    private const string Seed = "canary-seed-refresh-token";
    private static readonly Guid BranchId = Guid.Parse("0193b2c4-5d6e-7f80-9a1b-2c3d4e5f6a70");

    private readonly MetricCapture _metrics = new();
    private readonly MessageLogger<PrivacyCanaryJob> _logger = new();
    private readonly StubApi _api = new();

    public async Task InitializeAsync() => await ExecuteAsync("DELETE FROM platform.privacy_canary_session");

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _metrics.Dispose();

    [Fact]
    public async Task A_clean_run_reads_every_guest_surface_with_the_key_and_starts_its_search_outside_the_radius()
    {
        await RunAsync();

        Assert.Equal(1, Runs(CanaryRunOutcomes.Clean));
        Assert.Equal(0, _metrics.Sum(PrivacyCanaryMetrics.HitsTotal) + _metrics.Sum(PrivacyCanaryMetrics.ErrorsTotal));
        Assert.Equal(["/v1/branches/" + BranchId, "/v1/search", "/v1/search/suggestions"],
            _api.Requests.Select(request => request.Path));
        Assert.All(_api.Requests, request => Assert.Equal(RequestKey, request.CanaryKey));
        Assert.All(_api.Requests, request => Assert.Null(request.Authorization));
        var searchLatitude = double.Parse(_api.Requests[1].Query["lat"], CultureInfo.InvariantCulture);
        Assert.InRange(CanaryResponseScanner.DistanceMeters(searchLatitude, 77.624, 12.935, 77.624), 990, 1010);
        Assert.Equal("Canary Bakery", _api.Requests[2].Query["q"]);
        AssertLogsHoldNoSecret();
    }

    [Fact]
    public async Task A_marker_or_a_near_point_on_any_surface_is_a_hit_on_that_surface()
    {
        _api.Answers["/v1/branches/" + BranchId] =
            () => Json("""{"name":"Canary Bakery","location":{"lat":12.9351,"lon":77.6241}}""");
        _api.Answers["/v1/search/suggestions"] = () => Json($$"""{"items":[{"text":"{{Marker}}"}]}""");

        await RunAsync();

        Assert.Equal(1, Runs(CanaryRunOutcomes.Hit));
        Assert.Equal(1, Hits(CanarySurfaces.Profile));
        Assert.Equal(1, Hits(CanarySurfaces.Suggestions));
        Assert.Equal(0, Hits(CanarySurfaces.Search));
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Critical
            && entry.Message.Contains(CanarySurfaces.Profile, StringComparison.Ordinal));
        AssertLogsHoldNoSecret();
    }

    [Fact]
    public async Task A_refusal_an_error_page_a_timeout_or_a_failed_call_is_a_canary_error_never_a_clean_run()
    {
        _api.Answers["/v1/branches/" + BranchId] =
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>challenge</html>") };
        _api.Answers["/v1/search"] = () => new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        _api.Answers["/v1/search/suggestions"] = () => throw new HttpRequestException("refused /v1/search?q=x");

        await RunAsync();
        _api.Answers["/v1/search/suggestions"] = () => throw new TaskCanceledException("deadline");
        _api.Answers["/v1/search"] = () => Json(new string(' ', PrivacyCanaryJob.MaxAnswerBytes + 1) + "{}");
        await RunAsync();

        Assert.Equal(2, Runs(CanaryRunOutcomes.Error));
        Assert.Equal(2, Errors(CanarySurfaces.Profile));
        Assert.Equal(2, Errors(CanarySurfaces.Search));
        Assert.Equal(2, Errors(CanarySurfaces.Suggestions));
        Assert.Contains(_logger.Messages, message => message.Contains("status 429", StringComparison.Ordinal));
        Assert.Contains(_logger.Messages, message => message.Contains("timed out", StringComparison.Ordinal));
        Assert.Contains(_logger.Messages, message => message.Contains("answer too long", StringComparison.Ordinal));
        AssertLogsHoldNoSecret();
    }

    [Fact]
    public async Task A_shutdown_stops_the_run_instead_of_counting_an_error()
    {
        using var stopping = new CancellationTokenSource();
        _api.Answers["/v1/branches/" + BranchId] = () =>
        {
            stopping.Cancel();
            throw new TaskCanceledException();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(ct: stopping.Token));

        Assert.Equal(0, _metrics.Sum(PrivacyCanaryMetrics.RunsTotal) + _metrics.Sum(PrivacyCanaryMetrics.ErrorsTotal));
    }

    [Fact]
    public async Task A_shutdown_during_the_refresh_stops_the_run_too()
    {
        using var stopping = new CancellationTokenSource();
        _api.RefreshOverride = () =>
        {
            stopping.Cancel();
            throw new TaskCanceledException();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(account: true, ct: stopping.Token));

        Assert.Equal(0, _metrics.Sum(PrivacyCanaryMetrics.RunsTotal) + Errors(CanarySurfaces.SignedInProfile));
    }

    [Fact]
    public async Task The_signed_in_profile_is_read_with_a_refreshed_token_and_the_rotated_token_is_kept_encrypted()
    {
        await RunAsync(account: true);
        await RunAsync(account: true);

        var refreshes = _api.Requests.Where(request => request.Path == "/v1/auth/token/refresh").ToList();
        Assert.Equal([Seed, "rotated-1"], refreshes.Select(request => request.RefreshToken));
        Assert.Equal(["Bearer access-1", "Bearer access-2"], _api.Requests
            .Where(request => request.Authorization is not null).Select(request => request.Authorization));
        Assert.Equal(2, Runs(CanaryRunOutcomes.Clean));
        var stored = await StoredTokenAsync();
        Assert.NotNull(stored);
        Assert.DoesNotContain("rotated-2", Encoding.UTF8.GetString(stored));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_refused_refresh_breaks_the_chain_until_a_new_seed_is_configured(HttpStatusCode refusal)
    {
        _api.RefreshStatus = refusal;
        await RunAsync(account: true);
        _api.RefreshStatus = HttpStatusCode.OK;
        await RunAsync(account: true);

        Assert.Single(_api.Requests, request => request.Path == "/v1/auth/token/refresh");
        Assert.Equal(2, Errors(CanarySurfaces.SignedInProfile));
        Assert.Null(await StoredTokenAsync());

        await RunAsync(account: true, seed: "canary-second-seed-refresh-token");
        Assert.Equal("canary-second-seed-refresh-token", _api.Requests.Last(request => request.RefreshToken is not null)
            .RefreshToken);
        Assert.Equal(1, Runs(CanaryRunOutcomes.Clean));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, """{}""")]
    [InlineData(HttpStatusCode.OK, """{"accessToken":"access-1"}""")]
    [InlineData(HttpStatusCode.OK, """{"refreshToken":"rotated-1"}""")]
    [InlineData(HttpStatusCode.OK, "null")]
    public async Task A_refresh_without_a_usable_answer_is_an_error_and_keeps_the_chain(HttpStatusCode status,
        string answer)
    {
        _api.RefreshStatus = status;
        _api.RefreshAnswer = answer;

        await RunAsync(account: true);
        _api.RefreshStatus = HttpStatusCode.OK;
        _api.RefreshAnswer = null;
        await RunAsync(account: true);

        Assert.Equal(1, Errors(CanarySurfaces.SignedInProfile));
        Assert.Equal([Seed, Seed], _api.Requests.Where(request => request.RefreshToken is not null)
            .Select(request => request.RefreshToken));
    }

    [Fact]
    public async Task A_refresh_that_fails_or_a_stored_token_that_cant_be_read_is_an_error()
    {
        _api.RefreshThrows = true;
        await RunAsync(account: true);
        _api.RefreshThrows = false;
        await RunAsync(account: true);
        await ExecuteAsync("UPDATE platform.privacy_canary_session SET key_version = 9");
        await RunAsync(account: true);

        Assert.Equal(2, Errors(CanarySurfaces.SignedInProfile));
        Assert.Contains(
            _logger.Messages, message => message.Contains("HttpRequestException", StringComparison.Ordinal));
        Assert.Contains(
            _logger.Messages, message => message.Contains("CryptographicException", StringComparison.Ordinal));
    }

    [Fact]
    public void The_job_is_registered_only_with_a_probe_and_the_session_only_with_a_seed()
    {
        Assert.Empty(Registered(Settings(withProbe: false, seed: null)).GetServices<IJobHandler>());
        var guestOnly = Registered(Settings(withProbe: true, seed: null));
        // The runner finds a schedule's handler by its type.
        Assert.Equal(guestOnly.GetRequiredService<RecurringJob>().Type,
            Assert.Single(guestOnly.GetServices<IJobHandler>()).JobType);
        Assert.Equal(TimeSpan.FromMinutes(10), guestOnly.GetRequiredService<RecurringJob>().Interval);
        Assert.Null(guestOnly.GetService<CanaryAccountSession>());
        Assert.NotNull(Registered(Settings(withProbe: true, seed: Seed)).GetService<CanaryAccountSession>());
        var withSlash = Settings(withProbe: true, seed: null, baseUrl: "https://api.example.test/");
        Assert.Equal(new Uri("https://api.example.test/"), Registered(withSlash)
            .GetRequiredService<IHttpClientFactory>().CreateClient(PrivacyCanaryJob.HttpClientName).BaseAddress);
        Assert.Equal(new Uri("https://api.example.test/base/"), guestOnly
            .GetRequiredService<IHttpClientFactory>().CreateClient(PrivacyCanaryJob.HttpClientName).BaseAddress);
    }

    private ServiceProvider Registered(IConfiguration configuration)
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(database.DataSource)
            .AddSingleton(new PrivacyCanaryMetrics(_metrics.Factory));
        if (PrivacyCanaryOptions.From(configuration) is { } options) services.AddSingleton(options);
        PrivacyCanaryJob.Register(services, configuration);
        return services.BuildServiceProvider();
    }

    private async Task RunAsync(bool account = false, string seed = Seed, CancellationToken ct = default)
    {
        var configuration = Settings(withProbe: true, seed: account ? seed : null);
        var options = PrivacyCanaryOptions.From(configuration)!;
        var services = new ServiceCollection().AddLogging();
        PrivacyCanaryJob.Register(services, configuration);
        services.AddHttpClient(PrivacyCanaryJob.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _api);
        await using var provider = services.BuildServiceProvider();
        var session = account
            ? new CanaryAccountSession(
                database.DataSource, provider.GetRequiredService<FieldEncryptor>(), options.Probe!)
            : null;
        var job = new PrivacyCanaryJob(provider.GetRequiredService<IHttpClientFactory>(), options,
            new PrivacyCanaryMetrics(_metrics.Factory), _logger, session);
        await job.HandleAsync(null!, ct);
    }

    private static IConfiguration Settings(bool withProbe, string? seed,
        string baseUrl = "https://api.example.test/base")
    {
        var settings = new Dictionary<string, string?>
        {
            ["PrivacyCanary:Marker"] = Marker, ["PrivacyCanary:RequestKey"] = RequestKey,
            ["Security:FieldEncryption:CurrentKeyVersion"] = "1",
            ["Security:FieldEncryption:Keys:1"] = DatabaseApiFactory.TestFieldKey
        };
        if (withProbe)
        {
            settings["PrivacyCanary:BaseUrl"] = baseUrl;
            settings["PrivacyCanary:BranchId"] = BranchId.ToString();
            settings["PrivacyCanary:PrivateLatitude"] = "12.935";
            settings["PrivacyCanary:PrivateLongitude"] = "77.624";
            settings["PrivacyCanary:SearchText"] = "Canary Bakery";
            settings["PrivacyCanary:AccountRefreshToken"] = seed;
        }
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    private void AssertLogsHoldNoSecret() => Assert.All(_logger.Messages, message =>
    {
        Assert.DoesNotContain(Marker, message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Canary Bakery", message, StringComparison.Ordinal);
        Assert.DoesNotContain("/v1/", message, StringComparison.Ordinal);
        Assert.DoesNotContain("12.9", message, StringComparison.Ordinal);
    });

    private double Runs(string outcome) => _metrics.Sum(PrivacyCanaryMetrics.RunsTotal, ("outcome", outcome));

    private double Hits(string surface) => _metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", surface));

    private double Errors(string surface) => _metrics.Sum(PrivacyCanaryMetrics.ErrorsTotal, ("surface", surface));

    private async Task<byte[]?> StoredTokenAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<byte[]?>(
            "SELECT refresh_token_enc FROM platform.privacy_canary_session WHERE id = 1");
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record SeenRequest(string Path, Dictionary<string, string> Query, string? CanaryKey,
        string? Authorization, string? RefreshToken);

    /// <summary>The public API as the canary sees it: clean answers unless a test sets another.</summary>
    private sealed class StubApi : HttpMessageHandler
    {
        private int _refreshes;

        public List<SeenRequest> Requests { get; } = [];

        public Dictionary<string, Func<HttpResponseMessage>> Answers { get; } = new()
        {
            ["/v1/branches/" + BranchId] = () => Json("""{"name":"Canary Bakery","serviceArea":"Koramangala"}"""),
            ["/v1/search"] = () => Json(
                $$$"""{"location":{"lat":12.944,"lon":77.624},"results":[{"id":"{{{BranchId}}}"}]}"""),
            ["/v1/search/suggestions"] = () => Json("""{"items":[{"text":"Canary Bakery"}]}""")
        };

        public HttpStatusCode RefreshStatus { get; set; } = HttpStatusCode.OK;

        public string? RefreshAnswer { get; set; }

        public bool RefreshThrows { get; set; }

        public Func<HttpResponseMessage>? RefreshOverride { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.Replace("/base", "", StringComparison.Ordinal);
            var refreshToken = request.Content is null ? null
                : JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken)).RootElement
                    .GetProperty("refreshToken").GetString();
            Requests.Add(new SeenRequest(path, QueryOf(request.RequestUri),
                request.Headers.TryGetValues(PrivacyCanaryOptions.RequestKeyHeader, out var keys)
                    ? keys.Single()
                    : null,
                request.Headers.Authorization?.ToString(), refreshToken));
            if (path != "/v1/auth/token/refresh") return Answers[path]();
            if (RefreshThrows) throw new HttpRequestException("refused");
            if (RefreshOverride is { } answer) return answer();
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
    }
}
