using System.Diagnostics;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 3 (design §11, §13, §14; LEG-03, T-11): the privacy canary's settings, its request key, its counters
/// and the log and trace watch. How an answer is read is in <see cref="CanaryResponseScannerTests"/>.
/// </summary>
[Collection(TraceListenerTests.Name)]
public sealed class PrivacyCanaryTests : IDisposable
{
    internal const string Marker = "cnry-7Rk2Wq9Lm4Xz8Pv3Ts6Hd1Jb";
    internal const string RequestKey = "canary-request-key-for-tests-only-0123456789";
    internal static readonly Guid BranchId = Guid.Parse("0193b2c4-5d6e-7f80-9a1b-2c3d4e5f6a70");

    // A point in Bengaluru; the scanner's tests read points about 150 m and 300 m north of it.
    internal const double Latitude = 12.935;
    internal const double Longitude = 77.624;

    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    internal static Dictionary<string, string?> ProbeSettings() => new()
    {
        ["Marker"] = Marker, ["RequestKey"] = RequestKey, ["BaseUrl"] = "https://api.example.test",
        ["BranchId"] = BranchId.ToString(), ["PrivateLatitude"] = "12.935", ["PrivateLongitude"] = "77.624",
        ["SearchText"] = "Canary Bakery"
    };

    [Fact]
    public void Nothing_configured_is_off_and_a_full_probe_reads_with_its_defaults()
    {
        Assert.Null(PrivacyCanaryOptions.From(Configuration([])));

        var options = PrivacyCanaryOptions.From(Configuration(ProbeSettings()))!;

        Assert.Equal((Marker, RequestKey), (options.Marker, options.RequestKey));
        Assert.Equal(new CanaryProbeOptions(new Uri("https://api.example.test"), BranchId, Latitude, Longitude,
            "Canary Bakery", CanaryProbeOptions.DefaultSearchOffsetMeters,
            CanaryProbeOptions.DefaultRequestTimeoutSeconds, AccountRefreshToken: null), options.Probe);
    }

    [Fact]
    public void The_api_needs_only_the_marker_and_the_request_key()
    {
        var options = PrivacyCanaryOptions.From(
            Configuration(new() { ["Marker"] = Marker, ["RequestKey"] = RequestKey }));

        Assert.Null(options!.Probe);
    }

    [Theory]
    [InlineData("Marker", "too-short")]
    [InlineData("Marker", "has spaces in it, which a url would escape")]
    [InlineData("Marker", " ")]
    [InlineData("RequestKey", "")]
    [InlineData("RequestKey", "short")]
    [InlineData("BaseUrl", "ftp://api.example.test")]
    [InlineData("BaseUrl", "not a url")]
    [InlineData("BranchId", "branch-1")]
    [InlineData("PrivateLatitude", "91")]
    [InlineData("PrivateLatitude", "NaN")]
    [InlineData("PrivateLongitude", "")]
    [InlineData("PrivateLongitude", "-181")]
    [InlineData("SearchText", "")]
    [InlineData("SearchText", "Bakery " + Marker)]
    [InlineData("SearchText", "Bakery CNRY-7RK2WQ9LM4XZ8PV3TS6HD1JB")]
    [InlineData("Marker", "cnry-98450-12345-Wq9Lm4Xz8Pv")]
    [InlineData("SearchOffsetMeters", "100")]
    [InlineData("SearchOffsetMeters", "5001")]
    [InlineData("SearchOffsetMeters", "one km")]
    [InlineData("RequestTimeoutSeconds", "0")]
    [InlineData("RequestTimeoutSeconds", "31")]
    public void A_wrong_or_missing_setting_stops_the_host_at_start(string key, string value)
    {
        var settings = ProbeSettings();
        settings[key] = value;

        var refusal = Assert.Throws<InvalidOperationException>(
            () => PrivacyCanaryOptions.From(Configuration(settings)));

        Assert.Contains($"PrivacyCanary:{key}", refusal.Message);
        Assert.DoesNotContain(Marker, refusal.Message);
    }

    [Fact]
    public void A_request_key_alone_or_a_probe_alone_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() =>
            PrivacyCanaryOptions.From(Configuration(new() { ["RequestKey"] = RequestKey })));
        Assert.Throws<InvalidOperationException>(() =>
            PrivacyCanaryOptions.From(Configuration(new() { ["BaseUrl"] = "https://api.example.test" })));
    }

    [Fact]
    public void Configured_offsets_timeouts_the_account_seed_and_a_local_http_url_are_read()
    {
        var settings = ProbeSettings();
        settings["BaseUrl"] = "http://localhost:8080";
        settings["SearchOffsetMeters"] = "2500";
        settings["RequestTimeoutSeconds"] = "5";
        settings["AccountRefreshToken"] = "seed-refresh-token";

        var probe = PrivacyCanaryOptions.From(Configuration(settings))!.Probe!;

        Assert.Equal((new Uri("http://localhost:8080"), 2500, 5, "seed-refresh-token"),
            (probe.BaseUrl, probe.SearchOffsetMeters, probe.RequestTimeoutSeconds, probe.AccountRefreshToken));
    }

    [Fact]
    public void Only_a_request_carrying_the_key_is_the_canarys()
    {
        var options = PrivacyCanaryOptions.From(Configuration(ProbeSettings()))!;
        var canary = new CanaryRequests(options);
        using var services = new ServiceCollection().AddSingleton(canary).BuildServiceProvider();
        using var bare = new ServiceCollection().BuildServiceProvider();

        Assert.True(canary.Carries(RequestKey));
        Assert.False(canary.Carries(RequestKey + "x"));
        Assert.False(canary.Carries(null));
        Assert.True(CanaryRequests.IsCanary(Request(services, RequestKey)));
        Assert.False(CanaryRequests.IsCanary(Request(services, "guess")));
        Assert.False(CanaryRequests.IsCanary(Request(services, header: null)));
        Assert.False(CanaryRequests.IsCanary(Request(bare, RequestKey)));
    }

    [Fact]
    public void The_counters_start_at_zero_for_every_surface_and_outcome_and_count_each_event()
    {
        var canary = new PrivacyCanaryMetrics(metrics.Factory);
        canary.RecordZeros();
        canary.RecordHit(CanarySurfaces.Search);
        canary.RecordError(CanarySurfaces.Profile);
        canary.RecordRun(CanaryRunOutcomes.Hit);

        Assert.Equal(CanarySurfaces.All, metrics.All(PrivacyCanaryMetrics.HitsTotal)
            .Where(measurement => measurement.Value == 0).Select(measurement => measurement.Tags["surface"]));
        Assert.Equal(CanaryRunOutcomes.All, metrics.All(PrivacyCanaryMetrics.RunsTotal)
            .Where(measurement => measurement.Value == 0).Select(measurement => measurement.Tags["outcome"]));
        Assert.Equal(1, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Search)));
        Assert.Equal(1, metrics.Sum(PrivacyCanaryMetrics.ErrorsTotal, ("surface", CanarySurfaces.Profile)));
        Assert.Equal(1, metrics.Sum(PrivacyCanaryMetrics.RunsTotal, ("outcome", CanaryRunOutcomes.Hit)));
    }

    [Fact]
    public void A_marker_a_pattern_would_mask_is_still_counted_before_the_pattern_runs()
    {
        // S-20: an email's name is masked ("***@example.com"), so a watch that read only what leaves would miss it.
        var redaction = Redaction();

        var record = redaction.Redact("ItsNearby.Test", Values("Saw {Text}", ("Text", $"{Marker}@example.com")), null,
            null, null);

        Assert.DoesNotContain(Marker, record.Message);
        Assert.Equal(1, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Log)));
    }

    [Fact]
    public void A_span_that_leaves_with_the_marker_counts_a_trace_hit_in_a_tag_its_name_its_status_or_an_exception()
    {
        // S-21: spans go to the same third party as logs; a tag dropped by name never leaves, so it is no hit.
        var redaction = Redaction();
        using var exceptionEvents = new ExceptionEventRedaction(redaction);
        using var source = new ActivitySource("CanaryTraceWatchTest");
        using var listener = SampleAll(source.Name);
        var traceHits = () => metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Trace));
        var hygiene = new SpanHygieneProcessor(redaction);

        using (var clean = source.StartActivity("call out", ActivityKind.Client)!)
            hygiene.OnEnd(clean.SetTag("addressLine1", Marker).SetTag("note", "plain"));
        Assert.Equal(0, traceHits());
        using (var tagged = source.StartActivity("call out", ActivityKind.Client)!)
            hygiene.OnEnd(tagged.SetTag("note", $"{Marker}@example.com"));
        Assert.Equal(1, traceHits());
        using (var named = source.StartActivity($"call {Marker}", ActivityKind.Client)!)
            hygiene.OnEnd(named);
        Assert.Equal(2, traceHits());
        using (var failed = source.StartActivity("call out", ActivityKind.Client)!)
            hygiene.OnEnd(failed.SetStatus(ActivityStatusCode.Error, $"refused {Marker}"));
        Assert.Equal(3, traceHits());
        using (var thrown = source.StartActivity("call out", ActivityKind.Client)!)
            thrown.AddException(new InvalidOperationException($"refused {Marker}"));
        // The message is in the event twice: as itself and at the head of the stack trace.
        Assert.Equal(5, traceHits());
        Assert.Equal(0, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Log)));
    }

    [Fact]
    public void An_exception_on_a_span_that_is_not_recorded_never_leaves_so_it_is_not_a_hit()
    {
        var redaction = Redaction();
        using var exceptionEvents = new ExceptionEventRedaction(redaction);
        using var source = new ActivitySource("CanaryUnrecordedSpanTest");
        using var listener = new ActivityListener
        {
            ShouldListenTo = candidate => candidate.Name == source.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.PropagationData
        };
        ActivitySource.AddActivityListener(listener);

        using (var unrecorded = source.StartActivity("call out")!)
            unrecorded.AddException(new InvalidOperationException($"refused {Marker}"));

        Assert.Equal(0, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Trace)));
    }

    [Fact]
    public void A_record_that_leaves_with_the_marker_counts_a_log_hit_wherever_it_is()
    {
        var redaction = Redaction();
        var logHits = () => metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Log));

        redaction.Redact("ItsNearby.Test", Values("Branch {Name}", ("Name", "shop")), null, null, null);
        Assert.Equal(0, logHits());
        redaction.Redact("ItsNearby.Test", Values("Saw {Text}", ("Text", $"x {Marker.ToUpperInvariant()} y")), null,
            null, null);
        Assert.Equal(1, logHits());
        redaction.Redact("ItsNearby.Test", null, $"plain {Marker}", null, null);
        Assert.Equal(2, logHits());
        redaction.Redact("ItsNearby.Test", null, "plain", null, new InvalidOperationException(Marker));
        Assert.Equal(3, logHits());
        var scopes = new LoggerExternalScopeProvider();
        using (scopes.Push(new Dictionary<string, object?> { ["note"] = Marker }))
            redaction.Redact("ItsNearby.Test", null, "plain", scopes, null);
        Assert.Equal(4, logHits());
    }

    [Fact]
    public void A_marker_in_a_dropped_field_never_leaves_so_it_is_not_a_hit()
    {
        var redaction = Redaction();

        redaction.Redact("ItsNearby.Test", Values("At {AddressLine1}", ("AddressLine1", Marker)), null, null, null);

        Assert.Equal(0, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Log)));
    }

    [Fact]
    public void A_host_with_the_marker_configured_registers_the_canarys_shared_parts()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = "Testing", DisableDefaults = true
        });
        builder.Configuration.AddInMemoryCollection(ProbeSettings().Select(setting =>
            KeyValuePair.Create($"{PrivacyCanaryOptions.Section}:{setting.Key}", setting.Value)));
        builder.AddItsNearbyTelemetry(TelemetryHost.Worker);
        using var host = builder.Build();
        var bare = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = "Testing", DisableDefaults = true
        });
        bare.AddItsNearbyTelemetry(TelemetryHost.Worker);
        using var bareHost = bare.Build();

        Assert.NotNull(host.Services.GetService<CanaryRequests>());
        Assert.NotNull(host.Services.GetService<CanaryLogWatch>());
        Assert.Null(bareHost.Services.GetService<CanaryRequests>());
        Assert.Null(bareHost.Services.GetService<PrivacyCanaryMetrics>());
    }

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

    private LogRedaction Redaction()
    {
        var options = PrivacyCanaryOptions.From(Configuration(ProbeSettings()))!;
        return new LogRedaction(new UserIdHasher(new byte[32]),
            new CanaryLogWatch(options, new PrivacyCanaryMetrics(metrics.Factory)));
    }

    private static List<KeyValuePair<string, object?>> Values(string template,
        params (string Name, object? Value)[] values) =>
        values.Select(value => KeyValuePair.Create(value.Name, value.Value))
            .Append(KeyValuePair.Create(LogRedaction.OriginalFormat, (object?)template)).ToList();

    private static HttpContext Request(IServiceProvider services, string? header)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        if (header is not null) context.Request.Headers[PrivacyCanaryOptions.RequestKeyHeader] = header;
        return context;
    }

    internal static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            KeyValuePair.Create($"{PrivacyCanaryOptions.Section}:{setting.Key}", setting.Value))).Build();
}
