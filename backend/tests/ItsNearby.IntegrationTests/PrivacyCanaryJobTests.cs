using System.Globalization;
using System.Net;
using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.UnitTests;
using ItsNearby.Worker.PrivacyCanary;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using static ItsNearby.IntegrationTests.PrivacyCanaryStubApi;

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
    private readonly PrivacyCanaryStubApi _api = new(BranchId);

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
            () => Json($$$"""{"id":"{{{BranchId}}}","location":{"lat":12.9351,"lon":77.6241}}""");
        _api.Answers["/v1/search/suggestions"] = () => Json($$"""{"suggestions":[{"text":"{{Marker}}"}]}""");

        await RunAsync();
        // S-23: a distance on the branch's card places it, as the search starts a known 1000 m away.
        _api.Answers["/v1/search"] = () => Json($$"""{"results":[{"branchId":"{{BranchId}}","distanceKm":1.02}]}""");
        await RunAsync();

        Assert.Equal(2, Runs(CanaryRunOutcomes.Hit));
        Assert.Equal(2, Hits(CanarySurfaces.Profile));
        Assert.Equal(2, Hits(CanarySurfaces.Suggestions));
        Assert.Equal(1, Hits(CanarySurfaces.Search));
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
    public async Task An_answer_without_the_branch_or_without_its_list_is_a_canary_error_never_a_clean_run()
    {
        // S-22: the branch dropped out of the search (ranking, the search text or a field's name changed), the
        // profile answer is some other branch's, and suggestions came back in another shape.
        _api.Answers["/v1/branches/" + BranchId] = () => Json("""{"name":"Canary Bakery"}""");
        _api.Answers["/v1/search"] =
            () => Json("""{"results":[{"branchId":"0193b2c4-0000-7000-8000-000000000001"}]}""");
        _api.Answers["/v1/search/suggestions"] = () => Json("""{"items":[]}""");

        await RunAsync();

        Assert.Equal(1, Runs(CanaryRunOutcomes.Error));
        Assert.Equal(0, Runs(CanaryRunOutcomes.Clean));
        Assert.Equal(1, Errors(CanarySurfaces.Profile));
        Assert.Equal(1, Errors(CanarySurfaces.Search));
        Assert.Equal(1, Errors(CanarySurfaces.Suggestions));
        Assert.Equal(2, _logger.Messages.Count(message =>
            message.Contains("branch not in answer", StringComparison.Ordinal)));
        Assert.Contains(_logger.Messages,
            message => message.Contains("answer holds no suggestions list", StringComparison.Ordinal));
        AssertLogsHoldNoSecret();
    }

    [Fact]
    public async Task An_answer_past_the_limit_is_an_error_even_without_a_declared_length()
    {
        var padding = new string('x', PrivacyCanaryJob.MaxAnswerBytes);
        var tooLong = $$"""{"name":"Canary Bakery","padding":"{{padding}}"}""";
        _api.Answers["/v1/search"] =
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnsizedContent(tooLong) };
        _api.RefreshAnswer = tooLong;

        await RunAsync(account: true);

        Assert.Equal(1, Errors(CanarySurfaces.Search));
        Assert.Equal(1, Errors(CanarySurfaces.SignedInProfile));
        Assert.Contains(_logger.Messages, message => message.Contains("answer too long", StringComparison.Ordinal));
        Assert.Contains(_logger.Messages,
            message => message.Contains("refresh failed (HttpRequestException)", StringComparison.Ordinal));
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
    public async Task A_shutdown_after_the_api_rotated_the_token_still_keeps_the_new_one()
    {
        using var stopping = new CancellationTokenSource();
        _api.RefreshOverride = async () =>
        {
            // Read in full before the shutdown, as an answer is once the call returns: the API has rotated the token
            // and the shutdown falls between its answer and the save (architect review of slice 3).
            var rotated = Json("""{"accessToken":"access-1","refreshToken":"rotated-1"}""");
            await rotated.Content.LoadIntoBufferAsync();
            await stopping.CancelAsync();
            return rotated;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(account: true, ct: stopping.Token));
        _api.RefreshOverride = null;
        await RunAsync(account: true);

        Assert.Equal([Seed, "rotated-1"], _api.Requests.Where(request => request.RefreshToken is not null)
            .Select(request => request.RefreshToken));
        Assert.Equal(1, Runs(CanaryRunOutcomes.Clean));
    }

    [Fact]
    public async Task No_database_connection_waits_on_the_refresh_call()
    {
        // One connection in the pool: were it held across the call, the stub could not open one (CS-45).
        await using var onePool = NpgsqlDataSource.Create(database.ConnectionString + ";Maximum Pool Size=1;Timeout=2");
        var isOpenedDuringCall = false;
        _api.RefreshOverride = async () =>
        {
            await using var connection = await onePool.OpenConnectionAsync();
            isOpenedDuringCall = true;
            return Json("""{"accessToken":"access-1","refreshToken":"rotated-1"}""");
        };

        await RunAsync(account: true, sessionDataSource: onePool);

        Assert.True(isOpenedDuringCall);
        Assert.Equal(1, Runs(CanaryRunOutcomes.Clean));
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

    private async Task RunAsync(bool account = false, string seed = Seed, CancellationToken ct = default,
        NpgsqlDataSource? sessionDataSource = null)
    {
        var configuration = Settings(withProbe: true, seed: account ? seed : null);
        var options = PrivacyCanaryOptions.From(configuration)!;
        var services = new ServiceCollection().AddLogging();
        PrivacyCanaryJob.Register(services, configuration);
        services.AddHttpClient(PrivacyCanaryJob.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _api);
        await using var provider = services.BuildServiceProvider();
        var session = account
            ? new CanaryAccountSession(sessionDataSource ?? database.DataSource,
                provider.GetRequiredService<FieldEncryptor>(), options.Probe!)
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
}
