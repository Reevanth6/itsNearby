using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ItsNearby.Api;
using ItsNearby.Infrastructure;
using Npgsql;

namespace ItsNearby.ApiTests;

public sealed class PipelineTests
{
    [Fact]
    public async Task Liveness_reports_live_without_touching_the_database()
    {
        // ARC-09.3
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("live", (await ReadJsonAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Readiness_is_503_when_the_database_is_unreachable()
    {
        // ARC-09.3: the load balancer must stop routing to an instance without a database.
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("unavailable", (await ReadJsonAsync(response)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Every_response_carries_a_correlation_id()
    {
        // ARC-03.1
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/health/live");

        Assert.True(Guid.TryParse(response.Headers.GetValues(CorrelationMiddleware.Header).Single(), out _));
    }

    [Fact]
    public async Task Unhandled_failure_returns_internal_error_problem_without_details_outside_development()
    {
        // 03 §1.4, §4.2. The categories endpoint fails because the database is unreachable.
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/v1/categories");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await ReadJsonAsync(response);
        Assert.Equal("internal_error", problem.GetProperty("code").GetString());
        Assert.Equal("An unexpected error occurred.", problem.GetProperty("detail").GetString());
        Assert.Equal(response.Headers.GetValues(CorrelationMiddleware.Header).Single(),
            problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Guest_requests_over_the_limit_get_429_problem_with_retry_after()
    {
        // 03 §4.3 rate limiting; values come from configuration.
        await using var factory = new ApiFactory(
            settings: new Dictionary<string, string?>
            {
                ["RateLimiting:Guest:BurstRequests"] = "2",
                ["RateLimiting:Guest:RequestsPerMinute"] = "1"
            },
            clientIpAddress: IPAddress.Parse("203.0.113.7"));
        var client = factory.CreateClient();

        // Any guest endpoint counts; health endpoints are exempt (BUG-003), so use a plain path here.
        await client.GetAsync("/v1/does-not-exist");
        await client.GetAsync("/v1/does-not-exist");
        var limitedResponse = await client.GetAsync("/v1/does-not-exist");

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
        Assert.Equal("60", limitedResponse.Headers.GetValues("Retry-After").Single());
        Assert.Equal("rate_limited", (await ReadJsonAsync(limitedResponse)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Health_endpoints_answer_even_when_the_guest_rate_limit_is_used_up()
    {
        // BUG-003 (ARC-09.3): load-balancer probes must see the real health, never 429.
        await using var factory = new ApiFactory(
            settings: new Dictionary<string, string?>
            {
                ["RateLimiting:Guest:BurstRequests"] = "1",
                ["RateLimiting:Guest:RequestsPerMinute"] = "1"
            },
            clientIpAddress: IPAddress.Parse("203.0.113.8"));
        var client = factory.CreateClient();
        await client.GetAsync("/v1/does-not-exist"); // uses the only token
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/v1/does-not-exist")).StatusCode);

        var live = await client.GetAsync("/health/live");
        var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode); // the test database is unreachable
    }

    [Theory]
    [InlineData("0", "60", "BurstRequests")]
    [InlineData("20", "-1", "RequestsPerMinute")]
    public void Api_refuses_to_start_with_unusable_rate_limits(string burstRequests, string requestsPerMinute,
        string expectedSettingInMessage)
    {
        using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["RateLimiting:Guest:BurstRequests"] = burstRequests,
            ["RateLimiting:Guest:RequestsPerMinute"] = requestsPerMinute
        });

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains(expectedSettingInMessage, exception.Message);
    }

    [Fact]
    public async Task Requests_without_a_client_ip_share_one_guest_bucket()
    {
        await using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            ["RateLimiting:Guest:BurstRequests"] = "1",
            ["RateLimiting:Guest:RequestsPerMinute"] = "1"
        });
        var client = factory.CreateClient();

        await client.GetAsync("/v1/does-not-exist");
        var limitedResponse = await client.GetAsync("/v1/does-not-exist");

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
    }

    [Fact]
    public async Task Openapi_document_is_published()
    {
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/v1/categories", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Dev_otp_inbox_exists_in_development()
    {
        // 03 §1.7
        await using var factory = new ApiFactory("Development");

        var response = await factory.CreateClient().GetAsync("/dev/otp-inbox");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Dev_routes_return_404_outside_development()
    {
        // devops skill: /dev/* must be 404 outside Development.
        await using var factory = new ApiFactory("Staging");

        var response = await factory.CreateClient().GetAsync("/dev/otp-inbox");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_paths_are_404_problem_json_for_guests()
    {
        // 03 §4.2; the signed-in fallback policy (ST-010) must not turn a missing route into 401.
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/v1/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_known_path_with_the_wrong_method_is_404()
    {
        // Accepted trade-off of the 404 fallback (Program.cs): no 405, nothing revealed either way.
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().PostAsync("/v1/categories", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Local_development_secrets_stop_the_api_outside_development()
    {
        // ARC-08.2: appsettings.Development.json values never run in staging or production.
        await using var factory = new ApiFactory("Staging", new Dictionary<string, string?>
        {
            ["Security:OtpPepper"] = "local-dev-otp-pepper-not-a-secret-change-in-staging"
        });

        var error = await Record.ExceptionAsync(() => factory.CreateClient().GetAsync("/health/live"));

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("Local development secrets", error.Message);
    }

    [Fact]
    public async Task Placeholders_for_who_runs_the_service_stop_the_api_outside_development()
    {
        // BUG-098 (LEG-01): a deployment never publishes "to be added" for the company or the officer.
        await using var factory = new ApiFactory("Staging", new Dictionary<string, string?>
        {
            ["Legal:AllowPlaceholders"] = "false"
        });

        var error = await Record.ExceptionAsync(() => factory.CreateClient().GetAsync("/health/live"));

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("Legal:Operator:LegalName", error.Message);
    }

    [Fact]
    public async Task A_local_development_field_key_stops_the_api_outside_development()
    {
        // ARC-08.2 (security scan 2026-12-26): the column key is bytes, so it has a check of its own.
        var developmentKey = Convert.ToBase64String("local-dev-field-key-not-a-secret"u8);
        await using var factory = new ApiFactory("Staging", new Dictionary<string, string?>
        {
            ["Security:FieldEncryption:Keys:1"] = developmentKey
        });

        var error = await Record.ExceptionAsync(() => factory.CreateClient().GetAsync("/health/live"));

        Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("Local development secrets are not allowed in Staging", error.Message);
    }

    [Fact]
    public void Api_refuses_to_start_in_production_with_fake_adapters()
    {
        // ARC-06.3. Telemetry is configured, so the refusal is the adapters' (ST-082 refuses its absence first).
        using var factory = new ApiFactory("Production", ProductionTelemetry);

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("ARC-06.3", exception.Message);
    }

    [Fact]
    public void Api_refuses_to_start_in_production_without_an_otlp_endpoint()
    {
        // ST-082 design §2: production telemetry is not optional.
        using var factory = new ApiFactory("Production");

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("Telemetry:OtlpEndpoint", exception.Message);
    }

    private static readonly Dictionary<string, string?> ProductionTelemetry = new()
    {
        ["Telemetry:OtlpEndpoint"] = "http://127.0.0.1:1/",
        ["Telemetry:OtlpHeaders"] = "Authorization=Basic dGVzdDp0ZXN0",
        ["Telemetry:UserIdHashKey"] = "api-test-user-id-hash-key-not-a-secret-0123456789"
    };

    [Fact]
    public void Api_refuses_to_start_without_a_connection_string()
    {
        using var factory = new ApiFactory(settings: new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = " " });

        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("ConnectionStrings:Postgres", exception.Message);
    }

    [Theory]
    [InlineData("/custom/migrations")]
    [InlineData(null)]
    public void Startup_migration_failure_stops_the_api(string? migrationsPath)
    {
        // Database:MigrateOnStartup is for local/dev only; a failure must stop startup, not be ignored.
        var settings = new Dictionary<string, string?> { ["Database:MigrateOnStartup"] = "true" };
        if (migrationsPath is not null)
            settings["Database:MigrationsPath"] = migrationsPath;
        using var factory = new ApiFactory(settings: settings);

        Assert.ThrowsAny<NpgsqlException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task V2_billing_routes_are_hidden_while_the_flag_is_off()
    {
        // API-01.7, tester invariant 10
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/v2/billing/wallet");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("feature_disabled", (await ReadJsonAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task V2_billing_routes_reach_the_endpoint_when_the_flag_is_on()
    {
        await using var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            [$"FeatureFlags:{Flags.V2Billing}"] = "true"
        });

        var response = await factory.CreateClient().GetAsync("/v2/billing/wallet");

        Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
    }

    [Fact]
    public void Every_module_owns_a_distinct_schema()
    {
        // ARC-02.2: one Postgres schema per module.
        var schemas = ModuleCatalog.All.Select(module => module.Schema).ToList();

        Assert.Equal(14, schemas.Count);
        Assert.Equal(schemas.Count, schemas.Distinct().Count());
        Assert.All(schemas, schema => Assert.Matches("^[a-z]+$", schema));
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
}
