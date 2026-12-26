using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using OpenTelemetry.Trace;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 1 (design §2, §11): telemetry settings, sampling, inbound trace context, span hygiene and the host
/// wiring of the API and the worker.
/// </summary>
[Collection(TraceListenerTests.Name)]
public sealed class TelemetryHostingTests
{
    private const string Key = "unit-test-user-id-hash-key-not-a-secret-0123";

    [Fact]
    public void Without_an_endpoint_nothing_is_exported_and_ratios_follow_the_environment()
    {
        var staging = TelemetryOptions.From(Settings(), new TestHostEnvironment("Staging"), true);
        var production = TelemetryOptions.From(Settings(("UserIdHashKey", Key)),
            new TestHostEnvironment(Environments.Production), isEndpointRequiredInProduction: false);

        Assert.Null(staging.OtlpEndpoint);
        Assert.Equal(1.0, staging.TraceSampleRatio);
        Assert.Equal(32, staging.UserIdHashKey.Length);
        Assert.Equal(0.2, production.TraceSampleRatio);
    }

    [Theory]
    [InlineData("http://collector:4318", "http://collector:4318/")]
    [InlineData("https://otlp.example/otlp/", "https://otlp.example/otlp/")]
    [InlineData("https://otlp.example/otlp", "https://otlp.example/otlp/")]
    public void An_endpoint_gets_a_trailing_slash_for_the_signal_paths(string configured, string expected)
    {
        var options = TelemetryOptions.From(Settings(("OtlpEndpoint", configured), ("OtlpHeaders", "Authorization=x"),
            ("TraceSampleRatio", "0.5")), new TestHostEnvironment("Staging"), true);

        Assert.Equal((expected, "Authorization=x", 0.5),
            (options.OtlpEndpoint!.AbsoluteUri, options.OtlpHeaders, options.TraceSampleRatio));
    }

    [Theory]
    [InlineData("Staging", "OtlpEndpoint", "not a url", "absolute http or https")]
    [InlineData("Staging", "OtlpEndpoint", "ftp://collector/", "absolute http or https")]
    [InlineData("Staging", "TraceSampleRatio", "lots", "from 0 to 1")]
    [InlineData("Staging", "TraceSampleRatio", "-0.1", "from 0 to 1")]
    [InlineData("Staging", "TraceSampleRatio", "1.5", "from 0 to 1")]
    [InlineData("Staging", "TraceSampleRatio", "NaN", "from 0 to 1")]
    [InlineData("Staging", "UserIdHashKey", "short", "at least 32 bytes")]
    [InlineData("Staging", "UserIdHashKey", "local-dev-user-id-hash-key-0123456789abcdef", "Local development")]
    [InlineData("Production", "OtlpHeaders", "Authorization=x", "Telemetry:OtlpEndpoint")]
    [InlineData("Production", "OtlpEndpoint", "http://collector:4318/", "Telemetry:OtlpHeaders")]
    public void Unusable_settings_stop_the_host_at_start_up(string environment, string name, string value,
        string message)
    {
        var settings = name == "UserIdHashKey"
            ? Settings((name, value))
            : Settings((name, value), ("UserIdHashKey", Key));

        var refusal = Assert.Throws<InvalidOperationException>(() =>
            TelemetryOptions.From(settings, new TestHostEnvironment(environment), true));

        Assert.Contains(message, refusal.Message);
    }

    [Fact]
    public void Production_needs_the_user_id_key_even_where_the_endpoint_is_optional()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => TelemetryOptions.From(Settings(),
            new TestHostEnvironment(Environments.Production), isEndpointRequiredInProduction: false));

        Assert.Contains("Telemetry:UserIdHashKey", refusal.Message);
    }

    [Fact]
    public void A_development_key_is_accepted_in_development()
    {
        var options = TelemetryOptions.From(Settings(("UserIdHashKey", "local-dev-user-id-hash-key-0123456789abcdef")),
            new TestHostEnvironment(Environments.Development), true);

        Assert.Equal("local-dev-user-id-hash-key-0123456789abcdef"u8.ToArray(), options.UserIdHashKey);
    }

    [Theory]
    [InlineData(ActivityTraceFlags.Recorded, false, ActivityKind.Client, 0.0, SamplingDecision.RecordAndSample)]
    [InlineData(ActivityTraceFlags.None, false, ActivityKind.Server, 1.0, SamplingDecision.Drop)]
    [InlineData(ActivityTraceFlags.Recorded, true, ActivityKind.Server, 0.0, SamplingDecision.Drop)]
    [InlineData(ActivityTraceFlags.None, true, ActivityKind.Server, 1.0, SamplingDecision.RecordAndSample)]
    public void A_local_parent_decides_and_a_remote_one_does_not(ActivityTraceFlags parentFlags, bool isRemote,
        ActivityKind kind, double ratio, SamplingDecision expected)
    {
        var parent = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), parentFlags,
            isRemote: isRemote);

        var result = new TelemetrySampler(ratio).ShouldSample(
            new SamplingParameters(parent, parent.TraceId, "span", kind));

        Assert.Equal(expected, result.Decision);
    }

    [Theory]
    [InlineData(ActivityKind.Client, SamplingDecision.Drop)]
    [InlineData(ActivityKind.Consumer, SamplingDecision.RecordAndSample)]
    [InlineData(ActivityKind.Server, SamplingDecision.RecordAndSample)]
    public void A_new_trace_is_never_a_lone_client_call(ActivityKind kind, SamplingDecision expected)
    {
        // A-2: the worker's polls are database calls with no span around them.
        var result = new TelemetrySampler(1.0).ShouldSample(
            new SamplingParameters(default, ActivityTraceId.CreateRandom(), "span", kind));

        Assert.Equal(expected, result.Decision);
    }

    [Fact]
    public void An_inbound_trace_context_is_not_taken_but_ours_is_sent()
    {
        // S-4, A-3: a caller can't choose our trace id or its sampling.
        var propagator = new UntrustedInboundPropagator();
        var headers = new Dictionary<string, string>
        {
            ["traceparent"] = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01", ["baggage"] = "a=b"
        };

        propagator.ExtractTraceIdAndState(headers, (carrier, name, out value, out values) =>
        {
            value = ((Dictionary<string, string>)carrier!).GetValueOrDefault(name);
            values = null;
        }, out var traceId, out var traceState);
        using var activity = new Activity("outgoing").SetIdFormat(ActivityIdFormat.W3C).Start();
        var sent = new Dictionary<string, string>();
        propagator.Inject(activity, sent,
            (carrier, name, value) => ((Dictionary<string, string>)carrier!)[name] = value);

        Assert.Equal((null, null), (traceId, traceState));
        Assert.Null(propagator.ExtractBaggage(headers, null));
        Assert.Equal(activity.Id, sent["traceparent"]);
        Assert.Contains("traceparent", propagator.Fields);
    }

    [Fact]
    public void A_server_span_keeps_its_route_and_loses_the_url_client_and_headers()
    {
        using var source = new ActivitySource("hygiene-server");
        using var listener = SampleAll(source.Name);
        using var span = source.StartActivity("request", ActivityKind.Server)!;
        span.SetTag("http.request.method", "GET").SetTag("http.route", "/v1/grievances/{ticketNumber}")
            .SetTag("url.path", "/v1/grievances/GR-1234").SetTag("url.query", "contact=9845012345")
            .SetTag("url.full", "https://api/v1/grievances/GR-1234?contact=x").SetTag("client.address", "203.0.113.9")
            .SetTag("user_agent.original", "Agent").SetTag("http.request.header.authorization", "Bearer x")
            .SetTag("http.response.status_code", 200).SetStatus(ActivityStatusCode.Error, "for 9845012345");

        Hygiene().OnEnd(span);

        Assert.Equal(
            [
                new("http.request.method", "GET"), new("http.route", "/v1/grievances/{ticketNumber}"),
                new("url.path", "/v1/grievances/{ticketNumber}"), new("http.response.status_code", 200)
            ],
            span.TagObjects.ToList());
        Assert.Equal("GET /v1/grievances/{ticketNumber}", span.DisplayName);
        Assert.Equal((ActivityStatusCode.Error, "for +91XXXXXX2345"), (span.Status, span.StatusDescription));
    }

    [Fact]
    public void A_span_without_a_route_is_unmatched_and_a_client_span_keeps_its_name()
    {
        using var source = new ActivitySource("hygiene-unmatched");
        using var listener = SampleAll(source.Name);
        using var server = source.StartActivity("request", ActivityKind.Server)!;
        server.SetTag("http.request.method", "GET").SetTag("url.path", "/v1/x/9845012345");
        using var client = source.StartActivity("GET", ActivityKind.Client)!;
        client.SetTag("url.full", "https://photon/api?q=12 MG Road").SetTag("server.address", "photon");

        Hygiene().OnEnd(server);
        Hygiene().OnEnd(client);

        Assert.Equal(("GET (unmatched)", SpanHygieneProcessor.UnmatchedRoute),
            (server.DisplayName, server.GetTagItem("url.path")));
        Assert.Equal(("GET", "photon", null), (client.DisplayName, client.GetTagItem("server.address"),
            client.GetTagItem("url.full")));
        Assert.Null(client.StatusDescription);
    }

    [Fact]
    public void Every_other_text_tag_and_the_name_are_redacted_and_a_client_span_loses_its_path()
    {
        // S-13, S-14: a tag no list names (our own, or one a package bump adds) still leaves redacted.
        using var source = new ActivitySource("hygiene-tags");
        using var listener = SampleAll(source.Name);
        using var client = source.StartActivity("GET 9845012345", ActivityKind.Client)!;
        client.SetTag("url.path", "/search").SetTag("contact", "ravi contact text").SetTag("note", "call 9845012345")
            .SetTag("lat", "12.971234").SetTag("retries", 2);
        using var database = source.StartActivity("SELECT 'seed' FROM provider.branches", ActivityKind.Client)!;
        database.SetTag("db.system.name", "postgresql").SetTag("db.namespace", "itsnearby");

        Hygiene().OnEnd(client);
        Hygiene().OnEnd(database);

        Assert.Equal(
            [
                new("contact", LogRedactor.Redacted), new("note", "call +91XXXXXX2345"), new("lat", 12.971),
                new("retries", 2)
            ],
            client.TagObjects.ToList());
        Assert.Equal("GET +91XXXXXX2345", client.DisplayName);
        Assert.Equal(SpanHygieneProcessor.DatabaseSpanName, database.DisplayName);
        Assert.Equal("itsnearby", database.GetTagItem("db.namespace"));
    }

    private static SpanHygieneProcessor Hygiene() => new(new LogRedaction(new UserIdHasher(new byte[32])));

    [Fact]
    public void The_current_span_is_written_as_a_traceparent_and_worker_spans_link_to_valid_ones()
    {
        using var listener = SampleAll(TraceContexts.SourceName);
        Assert.Null(TraceContexts.Current());
        using (new Activity("old style").SetIdFormat(ActivityIdFormat.Hierarchical).Start())
            Assert.Null(TraceContexts.Current());
        string request;
        using (new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start())
            request = TraceContexts.Current()!;

        using var work = TraceContexts.StartLinked("job", [request, request, null, "garbage"])!;

        Assert.Equal(request, FormatOf(Assert.Single(work.Links)));
        Assert.Equal(ActivityKind.Consumer, work.Kind);
    }

    [Fact]
    public void A_span_exception_event_carries_only_redacted_text()
    {
        // S-3: Npgsql adds the exception as Postgres wrote it; the event's tags are supplied as it is added.
        using var redaction = new ExceptionEventRedaction();
        using var source = new ActivitySource(nameof(A_span_exception_event_carries_only_redacted_text));
        using var listener = SampleAll(source.Name);
        using var span = source.StartActivity("query")!;

        span.AddException(new InvalidOperationException("value \"9845012345\" is out of range"));

        var tags = Assert.Single(span.Events).Tags.ToDictionary(tag => tag.Key, tag => tag.Value);
        Assert.Equal("System.InvalidOperationException", tags["exception.type"]);
        Assert.Equal("value \"+91XXXXXX2345\" is out of range", tags["exception.message"]);
        Assert.DoesNotContain("9845012345", (string)tags["exception.stacktrace"]!);
    }

    [Fact]
    public async Task A_signed_in_callers_user_id_is_a_log_scope_and_a_guests_is_not()
    {
        var scopeSource = new LogScopeSource();
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(scopeSource)).BuildServiceProvider();
        services.GetRequiredService<ILoggerFactory>();
        var seen = new List<List<object?>>();
        var app = new ApplicationBuilder(services);
        app.UseUserLogScope().Run(_ =>
        {
            var current = new List<object?>();
            scopeSource.Scopes!.ForEachScope((scope, list) => list.Add(scope), current);
            seen.Add(current);
            return Task.CompletedTask;
        });
        var pipeline = app.Build();
        var userId = Guid.CreateVersion7();

        await pipeline(new DefaultHttpContext { RequestServices = services });
        await pipeline(new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SignedInUsers.UserIdClaim, userId.ToString())]))
        });

        Assert.Empty(seen[0]);
        Assert.Equal(userId, Assert.IsType<Dictionary<string, object>>(Assert.Single(seen[1]))["userId"]);
    }

    [Theory]
    [InlineData("/health/live", false)]
    [InlineData("/health/ready", false)]
    [InlineData("/v1/search", true)]
    public void Health_probes_are_not_traced(string path, bool isTraced) =>
        Assert.Equal(isTraced, TelemetryServices.IsTraced(new DefaultHttpContext { Request = { Path = path } }));

    [Fact]
    public void Outside_development_the_console_writes_json_and_without_an_endpoint_no_sdk_runs()
    {
        using var host = Build(Environments.Staging, TelemetryHost.Worker);

        var console = host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ConsoleLoggerOptions>>();
        Assert.Equal(JsonLogFormatter.FormatterName, console.Value.FormatterName);
        Assert.Null(host.Services.GetService<TracerProvider>());
        Assert.NotNull(host.Services.GetRequiredService<LogRedaction>());
    }

    [Theory]
    [InlineData("Development", "Authorization=Basic eA==")]
    [InlineData("Staging", null)]
    public void With_an_endpoint_the_sdk_runs_with_the_redaction_and_bounded_queues(string environment,
        string? headers)
    {
        using var host = Build(environment, TelemetryHost.Api, ("OtlpEndpoint", "http://127.0.0.1:1"),
            ("OtlpHeaders", headers));

        Assert.NotNull(host.Services.GetRequiredService<TracerProvider>());
        Assert.NotNull(host.Services.GetRequiredService<ExceptionEventRedaction>());
        Assert.IsType<UntrustedInboundPropagator>(host.Services.GetRequiredService<DistributedContextPropagator>());
        var console = host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ConsoleLoggerOptions>>();
        Assert.Equal(environment == "Development", console.Value.FormatterName != JsonLogFormatter.FormatterName);
        host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ItsNearby.Test").LogInformation("started");
    }

    [Fact]
    public void The_worker_keeps_the_runtime_propagator()
    {
        using var host = Build(Environments.Staging, TelemetryHost.Worker, ("OtlpEndpoint", "http://127.0.0.1:1"));

        Assert.NotNull(host.Services.GetRequiredService<TracerProvider>());
        Assert.IsNotType<UntrustedInboundPropagator>(host.Services.GetService<DistributedContextPropagator>());
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "HttpRequestException 503")]
    [InlineData(null, "HttpRequestException")]
    public void A_vendor_failure_is_described_by_its_type_and_status_only(HttpStatusCode? status, string expected)
    {
        var failure = new HttpRequestException("GET https://vendor/?phone=9845012345 failed", null, status);

        Assert.Equal(expected, VendorFailures.Describe(failure));
        Assert.Equal("TimeoutException", VendorFailures.Describe(new TimeoutException("9845012345")));
    }

    private static IHost Build(string environment, TelemetryHost telemetryHost,
        params (string Name, string? Value)[] settings)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment, DisableDefaults = true
        });
        builder.Configuration.AddInMemoryCollection(settings.Select(setting =>
            KeyValuePair.Create($"{TelemetryOptions.Section}:{setting.Name}", setting.Value)));
        builder.AddItsNearbyTelemetry(telemetryHost);
        return builder.Build();
    }

    private static IConfiguration Settings(params (string Name, string Value)[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            KeyValuePair.Create($"{TelemetryOptions.Section}:{setting.Name}", (string?)setting.Value))).Build();

    private static string FormatOf(ActivityLink link) =>
        $"00-{link.Context.TraceId.ToHexString()}-{link.Context.SpanId.ToHexString()}-"
        + $"{(int)link.Context.TraceFlags:x2}";

    private static ActivityListener SampleAll(string sourceName)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
