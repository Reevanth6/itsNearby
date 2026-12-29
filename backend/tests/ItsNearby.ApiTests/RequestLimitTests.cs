using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.ApiTests;

/// <summary>
/// BUG-030 (design §2, §6; 03 §1.4, §4.3): the request limits in the real pipeline. The paths don't exist, so a request
/// that passes the limit answers 404 without a database.
/// </summary>
public sealed class RequestLimitTests
{
    private const string OwnPage = "/v1/provider/nowhere";
    private const string Shop = "/v1/branches/nowhere/at-all";
    private const string WebOrigin = "https://web.test";

    [Fact]
    public async Task An_owner_has_a_limit_of_their_own_that_guests_at_the_same_address_dont_use_up()
    {
        await using var host = Host(("SignedIn:BurstRequests", "2"));
        var owner = host.TokenOf(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(Shop));
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(Shop));

        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(OwnPage, owner));
        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(OwnPage, owner));
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(OwnPage, owner));
        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(OwnPage, host.TokenOf(Guid.NewGuid())));

        Assert.Equal([("guest", 1), ("signed_in", 1)], host.Refused.Order());
    }

    [Theory]
    [InlineData("/v1/auth/token/refresh/nowhere")] // else the owner would be shown as signed out
    [InlineData("/v1/categories/nowhere/at-all")]
    [InlineData("/v1/localities/nowhere/at-all")]
    public async Task What_an_owners_page_needs_without_a_token_isnt_used_up_by_guests(string path)
    {
        await using var host = Host();
        await host.SendAsync(Shop);
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(Shop));

        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(path));
    }

    [Fact]
    public async Task A_shops_page_is_counted_by_address_though_signed_in()
    {
        // 05 T-06, ST-041 S-3: its answer has the shop's phone.
        await using var host = Host();

        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(Shop, host.TokenOf(Guid.NewGuid())));
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(Shop, host.TokenOf(Guid.NewGuid())));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("forged")]
    [InlineData("malformed")]
    [InlineData("huge")]
    public async Task A_token_that_isnt_valid_is_counted_by_address_and_never_fails_the_request(string kind)
    {
        await using var host = Host();
        string Token() => kind switch
        {
            "expired" => host.TokenOf(Guid.NewGuid(), minutesLeft: -10),
            "forged" => host.TokenOf(Guid.NewGuid()) + "x",
            "malformed" => "not.a.token",
            _ => new string('a', 16_000)
        };

        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(OwnPage, Token()));
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(OwnPage, Token()));
    }

    [Fact]
    public async Task A_refusal_can_be_read_by_the_web_and_a_preflight_costs_nothing()
    {
        await using var host = Host(("SignedIn:BurstRequests", "1"));
        var owner = host.TokenOf(Guid.NewGuid());
        for (var time = 0; time < 3; time++)
        {
            using var preflight = new HttpRequestMessage(HttpMethod.Options, OwnPage);
            preflight.Headers.Add("Access-Control-Request-Method", "GET");
            Assert.Equal(HttpStatusCode.NoContent, (await host.AnswerAsync(preflight)).StatusCode);
        }

        await host.SendAsync(OwnPage, owner);
        using var request = new HttpRequestMessage(HttpMethod.Get, OwnPage);
        var refused = await host.AnswerAsync(request, owner);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("60", refused.Headers.GetValues("Retry-After").Single());
        Assert.Equal(WebOrigin, refused.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Theory]
    [InlineData("/v1/me/nowhere")] // PUT /v1/me/consents adds rows at each call
    [InlineData("/v1/admin/nowhere")]
    [InlineData("/v1/media/nowhere/at-all")]
    [InlineData(OwnPage)]
    public async Task A_persons_changes_have_a_lower_limit_on_all_their_own_paths(string path)
    {
        await using var host = Host(("SignedIn:BurstRequests", "50"), ("Writes", "1"));
        var person = host.TokenOf(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(path, person, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync(path, person, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.NotFound, await host.SendAsync(path, person));
    }

    [Fact]
    public async Task A_refusal_on_an_endpoint_with_its_own_limit_is_counted_as_that()
    {
        await using var host = Host();
        await host.SendAsync(Shop);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/otp/verify");
        request.Content = JsonContent.Create(new { });
        await host.AnswerAsync(request);

        Assert.Equal([("endpoint", 1)], host.Refused);
    }

    [Fact]
    public async Task A_refused_path_that_is_no_endpoint_at_all_is_counted_as_a_guests()
    {
        await using var host = Host();
        await host.SendAsync("/robots.txt"); // the fallback leaves out what looks like a file

        Assert.Equal(HttpStatusCode.TooManyRequests, await host.SendAsync("/robots.txt"));
        Assert.Equal([("guest", 1)], host.Refused);
    }

    [Fact]
    public async Task What_ships_is_what_the_design_says()
    {
        await using var factory = new ApiFactory();
        var limits = RequestLimitOptions.From(factory.Services.GetRequiredService<IConfiguration>());

        Assert.Equal((20, 60), Numbers(limits.Guest));
        Assert.Equal((60, 300), Numbers(limits.SignedIn));
        Assert.Equal((100, 300), Numbers(limits.Lists));
        Assert.Equal((20, 60), Numbers(limits.Refresh));

        static (int, int) Numbers(RequestBucketOptions bucket) => (bucket.BurstRequests, bucket.RequestsPerMinute);
    }

    [Fact]
    public async Task Every_read_counted_by_the_person_was_decided_on()
    {
        // A new read here answers 300 times a minute for each person. Add it only when it shows no other person's phone
        // or data, or has a limit of its own; else keep it off these paths (BUG-030 design §2; 05 T-06). Changes are
        // under the write limit.
        await using var factory = new ApiFactory();
        var reads = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => RequestLimits.IsPersonPath("/" + endpoint.RoutePattern.RawText!.TrimStart('/'))
                && endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("GET"))
            .Select(endpoint => endpoint.RoutePattern.RawText!.TrimEnd('/')).Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                // Staff only, behind the second factor; branch-contacts shows shops' numbers to be checked, and a
                // report shows what people said, never who said it (ST-071).
                "/v1/admin/branch-contacts",
                "/v1/admin/branch-contacts/{branchId:guid}",
                "/v1/admin/branch-locations",
                "/v1/admin/branch-locations/{branchId:guid}",
                "/v1/admin/business-renames",
                "/v1/admin/business-renames/{businessId:guid}",
                "/v1/admin/business-websites",
                "/v1/admin/business-websites/{businessId:guid}",
                "/v1/admin/businesses",
                "/v1/admin/businesses/{id:guid}",
                "/v1/admin/grievances",
                "/v1/admin/grievances/{id:guid}",
                "/v1/admin/reports",
                "/v1/admin/reports/counts",
                "/v1/admin/reports/{id:guid}",
                "/v1/admin/search/zero-results",
                "/v1/admin/users/{id:guid}",
                "/v1/admin/verification/cases",
                "/v1/admin/verification/cases/{caseId:guid}",
                "/v1/admin/verification/cases/{caseId:guid}/evidence/{evidenceId:guid}/content",
                "/v1/admin/verification/summary",
                // The person's own account and uploads.
                "/v1/me",
                "/v1/me/account-closure",
                "/v1/me/consents",
                "/v1/me/data-exports/{id:guid}",
                "/v1/me/deletion-requests",
                "/v1/me/search-history",
                "/v1/me/search-history/settings",
                "/v1/me/sessions",
                "/v1/media/{mediaId:guid}",
                // The businesses, branches, offers and claims of the person's own, and what is reported as wrong
                // with them.
                "/v1/provider/branches/{branchId:guid}",
                "/v1/provider/branches/{branchId:guid}/offers",
                "/v1/provider/branches/{branchId:guid}/public-preview",
                "/v1/provider/branches/{branchId:guid}/schedule",
                "/v1/provider/businesses",
                "/v1/provider/businesses/{businessId:guid}",
                "/v1/provider/businesses/{businessId:guid}/branches",
                "/v1/provider/claims",
                "/v1/provider/claims/{claimId:guid}",
                "/v1/provider/live-status-options",
                "/v1/provider/offers/{offerId:guid}",
                "/v1/provider/reports",
            ], reads);
    }

    /// <summary>One request for each bucket, a minute apart, unless a test says otherwise.</summary>
    private static LimitedHost Host(params (string Setting, string Value)[] changes)
    {
        var settings = new Dictionary<string, string?> { ["Web:AllowedOrigins:0"] = WebOrigin };
        foreach (var kind in new[] { "Guest", "SignedIn", "Lists", "Refresh" })
        {
            settings[$"RateLimiting:{kind}:BurstRequests"] = "1";
            settings[$"RateLimiting:{kind}:RequestsPerMinute"] = "1";
        }
        foreach (var (setting, value) in changes)
            settings[setting == "Writes" ? "RateLimits:WritesPerUserPerMinute" : $"RateLimiting:{setting}"] = value;
        return new LimitedHost(settings);
    }

    private sealed class LimitedHost : IAsyncDisposable
    {
        private readonly ApiFactory _factory;
        private readonly HttpClient _client;
        private readonly MeterListener _listener = new();
        private readonly Dictionary<string, int> _refused = [];

        public LimitedHost(Dictionary<string, string?> settings)
        {
            _factory = new ApiFactory(settings: settings, clientIpAddress: IPAddress.Parse("203.0.113.7"));
            _client = _factory.CreateClient();
            var meters = _factory.Services.GetRequiredService<IMeterFactory>();
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Name == RequestLimitMetrics.RefusedTotal && instrument.Meter.Scope == meters)
                    listener.EnableMeasurementEvents(instrument);
            };
            _listener.SetMeasurementEventCallback<long>((_, count, tags, _) =>
            {
                var limit = (string)tags[0].Value!;
                lock (_refused) _refused[limit] = _refused.GetValueOrDefault(limit) + (int)count;
            });
            _listener.Start();
        }

        public IEnumerable<(string Limit, int Count)> Refused =>
            _refused.Where(limit => limit.Value > 0).Select(limit => (limit.Key, limit.Value));

        public string TokenOf(Guid person, int minutesLeft = 5)
        {
            var now = DateTimeOffset.UtcNow;
            return new AccessTokens(new SessionOptions { SigningKey = ApiFactory.TestSigningKey })
                .Create(person, Guid.NewGuid(), now.AddMinutes(-20), now.AddMinutes(minutesLeft));
        }

        public async Task<HttpStatusCode> SendAsync(string path, string? token = null, HttpMethod? method = null)
        {
            using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
            using var response = await AnswerAsync(request, token);
            return response.StatusCode;
        }

        public Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, string? token = null)
        {
            request.Headers.Add("Origin", WebOrigin);
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _client.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            _listener.Dispose();
            _client.Dispose();
            await _factory.DisposeAsync();
        }
    }
}
