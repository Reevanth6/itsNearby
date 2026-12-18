using System.Net;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Adapters.WebRevalidation;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 4c (design §22.3, §25; security S-8, S-10): the worker's call to the web's refresh route, against a
/// stub web. The secret travels only in the Authorization header; a refusal fails at once and leaves the circuit
/// alone; a 5xx is tried again; every attempt is counted in <c>external_calls_total</c> (ARC-06).
/// </summary>
public sealed class HttpWebRevalidatorTests : IDisposable
{
    private const string Secret = "worker-and-web-shared-secret-0123456789";
    private static readonly Guid BranchId = Guid.Parse("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

    private readonly MetricCapture metrics = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);
    private readonly StubWeb web = new();

    public void Dispose()
    {
        metrics.Dispose();
        web.Dispose();
    }

    private string[] Outcomes() => metrics.All(ExternalCallMetrics.CounterName)
        .Where(call => call.HasTags(("adapter", WebRevalidationOptions.AdapterName)))
        .Select(call => (string)call.Tags["outcome"]!).ToArray();

    [Theory]
    [InlineData("https://web.internal", "https://web.internal/api/revalidate")]
    [InlineData("https://web.internal/", "https://web.internal/api/revalidate")]
    [InlineData("http://web.internal:3000/site", "http://web.internal:3000/site/api/revalidate")]
    public async Task A_refresh_posts_the_branch_id_with_the_secret_in_the_authorization_header(string baseUrl,
        string expectedUrl)
    {
        await Revalidator(Options(baseUrl)).RevalidateBranchAsync(BranchId, CancellationToken.None);

        var request = Assert.Single(web.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(expectedUrl, request.Url);
        Assert.Equal($"Bearer {Secret}", request.Authorization);
        Assert.Equal($$"""{"branchId":"{{BranchId}}"}""", request.Body);
        Assert.DoesNotContain(Secret, request.Url, StringComparison.Ordinal);
        Assert.Equal([ExternalCallOutcomes.Success], Outcomes());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_refusal_fails_at_once_and_leaves_the_circuit_closed(HttpStatusCode refusal)
    {
        var revalidator = Revalidator(Options(failuresToOpen: 1));
        web.Answers.Enqueue(refusal);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(
            () => revalidator.RevalidateBranchAsync(BranchId, CancellationToken.None));
        await revalidator.RevalidateBranchAsync(BranchId, CancellationToken.None);

        Assert.Equal(refusal, failure.StatusCode);
        Assert.Equal(2, web.Requests.Count);
        Assert.Equal([ExternalCallOutcomes.Failure, ExternalCallOutcomes.Success], Outcomes());
    }

    [Fact]
    public async Task A_web_that_is_down_is_tried_again_twice_then_the_refresh_fails()
    {
        for (var answer = 0; answer < 3; answer++) web.Answers.Enqueue(HttpStatusCode.ServiceUnavailable);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Revalidator(Options()).RevalidateBranchAsync(BranchId, CancellationToken.None));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
        Assert.Equal(3, web.Requests.Count);
        Assert.Equal(Enumerable.Repeat(ExternalCallOutcomes.Failure, 3), Outcomes());
    }

    [Fact]
    public async Task A_web_that_does_not_answer_in_time_is_a_timeout()
    {
        web.IsStalled = true;

        await Assert.ThrowsAsync<TimeoutException>(() =>
            Revalidator(Options(timeoutMilliseconds: 50, retries: 0)).RevalidateBranchAsync(BranchId,
                CancellationToken.None));

        Assert.Equal([ExternalCallOutcomes.Timeout], Outcomes());
    }

    [Fact]
    public async Task An_open_circuit_refuses_the_next_refresh_without_calling_the_web()
    {
        var revalidator = Revalidator(Options(retries: 0, failuresToOpen: 1));
        web.Answers.Enqueue(HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => revalidator.RevalidateBranchAsync(BranchId, CancellationToken.None));
        await Assert.ThrowsAsync<ExternalCallRejectedException>(
            () => revalidator.RevalidateBranchAsync(BranchId, CancellationToken.None));

        Assert.Single(web.Requests);
        Assert.Equal([ExternalCallOutcomes.Failure, ExternalCallOutcomes.Rejected], Outcomes());
    }

    [Fact]
    public void The_shipped_values_are_the_build_defaults_and_become_the_call_options()
    {
        var options = WebRevalidationOptions.From(Settings(new() { ["BaseUrl"] = "https://web.internal" }),
            isProduction: true);

        Assert.Equal(new ExternalCallOptions(TimeSpan.FromSeconds(5), 2, 5, TimeSpan.FromSeconds(60)), options.Calls);
    }

    [Fact]
    public void Configured_values_are_read()
    {
        var options = WebRevalidationOptions.From(Settings(new()
        {
            ["BaseUrl"] = "http://localhost:3000", ["Secret"] = Secret, ["TimeoutMilliseconds"] = "250",
            ["Retries"] = "0", ["FailuresToOpen"] = "3", ["OpenForSeconds"] = "9"
        }), isProduction: false);

        Assert.Equal(Secret, options.Secret);
        Assert.Equal(new ExternalCallOptions(TimeSpan.FromMilliseconds(250), 0, 3, TimeSpan.FromSeconds(9)),
            options.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("web.internal")]
    [InlineData("ftp://web.internal")]
    [InlineData("/relative")]
    public void A_base_url_that_is_not_an_http_address_stops_the_start(string? baseUrl)
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            WebRevalidationOptions.From(Settings(new() { ["BaseUrl"] = baseUrl }), isProduction: false));

        Assert.Contains("BaseUrl", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_needs_https_so_the_secret_never_crosses_a_network_in_clear()
    {
        var plain = Settings(new() { ["BaseUrl"] = "http://web.internal" });

        var failure = Assert.Throws<InvalidOperationException>(() =>
            WebRevalidationOptions.From(plain, isProduction: true));
        WebRevalidationOptions.From(plain, isProduction: false);

        Assert.Contains("https in Production", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("TimeoutMilliseconds", "0")]
    [InlineData("Retries", "-1")]
    [InlineData("FailuresToOpen", "0")]
    [InlineData("OpenForSeconds", "0")]
    public void An_unusable_number_stops_the_start(string name, string value)
    {
        var settings = Settings(new() { ["BaseUrl"] = "https://web.internal", [name] = value });

        Assert.Throws<InvalidOperationException>(() => WebRevalidationOptions.From(settings, isProduction: true));
    }

    [Fact]
    public void No_retries_is_allowed()
    {
        var settings = Settings(new() { ["BaseUrl"] = "https://web.internal", ["Retries"] = "0" });

        Assert.Equal(0, WebRevalidationOptions.From(settings, isProduction: true).Retries);
    }

    private HttpWebRevalidator Revalidator(WebRevalidationOptions options)
    {
        var services = new ServiceCollection();
        services.AddHttpClient(WebRevalidationOptions.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => web);
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();
        return new HttpWebRevalidator(factory, options, new SystemClock());
    }

    private static WebRevalidationOptions Options(string baseUrl = "https://web.internal",
        int timeoutMilliseconds = 5000, int retries = 2, int failuresToOpen = 5) =>
        new()
        {
            BaseUrl = baseUrl, Secret = Secret, TimeoutMilliseconds = timeoutMilliseconds, Retries = retries,
            FailuresToOpen = failuresToOpen
        };

    private static IConfiguration Settings(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(
            value => $"{WebRevalidationOptions.Section}:{value.Key}", value => value.Value)).Build();

    private sealed record SeenRequest(HttpMethod Method, string Url, string? Authorization, string Body);

    /// <summary>Answers with the queued statuses, then 204; or never, when stalled. Records what it was sent.</summary>
    private sealed class StubWeb : HttpMessageHandler
    {
        public Queue<HttpStatusCode> Answers { get; } = new();

        public List<SeenRequest> Requests { get; } = [];

        public bool IsStalled { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Requests.Add(new SeenRequest(request.Method, request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(), body));
            if (IsStalled) await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(Answers.TryDequeue(out var status) ? status : HttpStatusCode.NoContent);
        }
    }
}
