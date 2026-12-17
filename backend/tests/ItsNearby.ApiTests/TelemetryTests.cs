using System.Diagnostics;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace ItsNearby.ApiTests;

/// <summary>
/// Activity listeners are process-wide, so a test host would also see other tests' requests: these tests run alone.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TelemetryCollection
{
    public const string Name = "Telemetry";
}

/// <summary>
/// ST-082 slice 1 end to end: what the API hands the OTLP exporter for a real request (ARC-09.1; security review
/// S-2 to S-6). Exporters are replaced by in-process captures after the API's own processors.
/// </summary>
[Collection(TelemetryCollection.Name)]
public sealed class TelemetryTests
{
    private const string ProbePath = "/telemetry-probe";
    private const string ClientProbePath = "/telemetry-client-probe";
    private static readonly Guid SeededUserId = Guid.Parse("0193b2c4-5d6e-7f80-9a1b-2c3d4e5f6a7b");

    // Every spelling the redactor must catch; none may leave the process.
    private static readonly string[] Seeds =
    [
        "98450", "೯೮೪೫೦", "９８４５", "ravi.kumar", "971234", "594567", "MG Road Seed", "ravi contact text",
        "SEEDQUERY", "SeedAgent", "Key (phone_e164)", SeededUserId.ToString()
    ];

    [Fact]
    public async Task An_exported_log_record_holds_no_seeded_personal_data()
    {
        var capture = new Capture();
        await using var factory = TelemetryFactory(capture);

        var response = await factory.CreateClient().GetAsync(ProbePath);

        Assert.True(response.IsSuccessStatusCode);
        var record = Assert.Single(capture.Logs, log => log.Category == typeof(TelemetryTests).FullName);
        var exported = record.AllText();
        Assert.All(Seeds, seed => Assert.DoesNotContain(seed, exported));
        Assert.Contains("+91XXXXXX2345", record.Message);
        Assert.Contains("***@example.com", record.Message);
        Assert.Contains("12.971,77.595", record.Message);
        Assert.Contains(new KeyValuePair<string, string>("addressLine1", LogRedactor.Redacted), record.Attributes);
        Assert.Contains(new KeyValuePair<string, string>(RedactingLogProcessor.ModuleAttribute, "ApiTests"),
            record.Attributes);
        Assert.Matches("^[0-9a-f]{64}$", record.Attributes.Single(attribute => attribute.Key == "UserId").Value);
        Assert.StartsWith("System.InvalidOperationException: Send failed for +91XXXXXX2345 ---> "
                          + "Npgsql.PostgresException: 23505: duplicate key", record.Exception);
        Assert.Contains("(SQLSTATE 23505, constraint ux_users_phone)", record.Exception);
    }

    [Fact]
    public async Task A_request_span_holds_the_route_not_the_url_client_or_inbound_trace()
    {
        // S-4, S-5 and A-3: the query string, the client and a trace id the caller chose never reach a span.
        var capture = new Capture();
        await using var factory = TelemetryFactory(capture);
        var client = factory.CreateClient();
        var inboundTraceId = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "/v1/search?q=SEEDQUERY%209845012345&lat=12.971234&lon=77.594567");
        request.Headers.Add("traceparent",
            $"00-{inboundTraceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        request.Headers.UserAgent.ParseAdd("SeedAgent/1.0");

        await client.SendAsync(request);

        var span = await capture.ServerSpanAsync("/v1/search");
        Assert.NotEqual(inboundTraceId, span.TraceId);
        Assert.Equal("/v1/search", span.GetTagItem("url.path"));
        Assert.Equal("GET /v1/search", span.DisplayName);
        var tags = string.Join("\n", span.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"));
        Assert.All(Seeds, seed => Assert.DoesNotContain(seed, tags));
        Assert.DoesNotContain("url.query", tags);
        Assert.DoesNotContain("client.address", tags);
    }

    [Fact]
    public async Task A_path_that_matches_no_route_is_named_unmatched_not_by_its_value()
    {
        var capture = new Capture();
        await using var factory = TelemetryFactory(capture);

        await factory.CreateClient().GetAsync("/v1/no-such-thing/9845012345");

        var span = await capture.ServerSpanAsync(SpanHygieneProcessor.UnmatchedRoute, "{*path:nonfile}");
        Assert.DoesNotContain("98450", string.Join("\n", span.TagObjects.Select(tag => $"{tag.Value}")));
    }

    [Fact]
    public async Task A_client_span_and_an_unlisted_tag_leave_redacted_with_no_query_or_path()
    {
        // S-13, S-14: a call out whose URL holds search text and a phone, and a tag no list names.
        var capture = new Capture();
        await using var factory = TelemetryFactory(capture);

        await factory.CreateClient().GetAsync(ClientProbePath);

        var server = await capture.ServerSpanAsync(SpanHygieneProcessor.UnmatchedRoute, "{*path:nonfile}");
        Assert.Equal(LogRedactor.Redacted, server.GetTagItem("contact"));
        var client = capture.Spans.Single(
            span => span.Kind == ActivityKind.Client && span.ParentSpanId == server.SpanId);
        var exported = string.Join(" ", client.TagObjects.Select(tag => $"{tag.Key}={tag.Value}")
            .Append(client.DisplayName));
        Assert.All(Seeds, seed => Assert.DoesNotContain(seed, exported));
        Assert.Null(client.GetTagItem("url.path"));
    }

    private static WebApplicationFactory<Program> TelemetryFactory(Capture capture)
    {
        var factory = new ApiFactory(settings: new Dictionary<string, string?>
        {
            // Nothing listens there: the OTLP exporter's sends fail quietly, the captures below see everything.
            ["Telemetry:OtlpEndpoint"] = "http://127.0.0.1:1/",
            ["Telemetry:UserIdHashKey"] = "api-test-user-id-hash-key-not-a-secret-0123456789"
        });
        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStartupFilter>(new ProbeStartupFilter());
            services.ConfigureOpenTelemetryLoggerProvider(logging =>
                logging.AddProcessor(new SimpleLogRecordExportProcessor(capture.LogExporter)));
            services.ConfigureOpenTelemetryTracerProvider(tracing =>
                tracing.AddProcessor(new SimpleActivityExportProcessor(capture.SpanExporter)));
        }));
    }

    /// <summary>Logs one record that carries every kind of personal data the redactor knows.</summary>
    private sealed class ProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path == ClientProbePath)
                {
                    await CallOutAsync();
                    context.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }
                if (context.Request.Path != ProbePath)
                {
                    await nextMiddleware(context);
                    return;
                }
                var logger = context.RequestServices.GetRequiredService<ILogger<TelemetryTests>>();
                using (logger.BeginScope(new Dictionary<string, object> { ["addressLine1"] = "12 MG Road Seed" }))
                    LogEverySeed(logger);
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            });
            next(app);
        };

        /// <summary>Nothing listens on port 1: the call fails at once, and its span is still exported.</summary>
        private static async Task CallOutAsync()
        {
            Activity.Current?.SetTag("contact", "ravi contact text");
            using var client = new HttpClient();
            try
            {
                await client.GetAsync("http://127.0.0.1:1/search/9845012345?q=SEEDQUERY&lat=12.971234");
            }
            catch (HttpRequestException)
            {
                // Expected: only the span matters.
            }
        }

        private static void LogEverySeed(ILogger logger)
        {
            var failure = new InvalidOperationException("Send failed for +91 98450 12345",
                new PostgresException("duplicate key value violates unique constraint", "ERROR", "ERROR", "23505",
                    detail: "Key (phone_e164)=(+919845012345) already exists.", constraintName: "ux_users_phone"));
            logger.LogWarning(failure, "Note {Note} from {Contact} for {UserId}",
                "call 098450 12345 or ೯೮೪೫೦೧೨೩೪೫ or ＋９１９８４５０１２３４５, mail ravi.kumar@example.com, at 12.971234,77.594567",
                "ravi contact text", SeededUserId);
        }
    }

    private sealed record ExportedLog(string Category, string Message, string? Body,
        IReadOnlyList<KeyValuePair<string, string>> Attributes, string? Exception, string? ExceptionMessage)
    {
        public string AllText() => string.Join("\n", new[] { Message, Body, Exception, ExceptionMessage }
            .Concat(Attributes.Select(attribute => $"{attribute.Key}={attribute.Value}")));
    }

    private sealed class Capture
    {
        public List<ExportedLog> Logs { get; } = [];
        public List<Activity> Spans { get; } = [];
        public BaseExporter<LogRecord> LogExporter { get; }
        public BaseExporter<Activity> SpanExporter { get; }

        public Capture()
        {
            LogExporter = new DelegatingExporter<LogRecord>(record =>
            {
                lock (Logs)
                    Logs.Add(new ExportedLog(record.CategoryName ?? "", record.FormattedMessage ?? "",
                        record.Body,
                        (record.Attributes ?? []).Select(attribute =>
                            new KeyValuePair<string, string>(attribute.Key, $"{attribute.Value}")).ToList(),
                        record.Exception?.ToString(), record.Exception?.Message));
            });
            SpanExporter = new DelegatingExporter<Activity>(span =>
            {
                lock (Spans) Spans.Add(span);
            });
        }

        /// <summary>The server span ends just after the response is sent, so it is waited for.</summary>
        public async Task<Activity> ServerSpanAsync(params string[] routes)
        {
            for (var attempt = 0; attempt < 50; attempt++)
            {
                lock (Spans)
                {
                    var span = Spans.FirstOrDefault(span => span.Kind == ActivityKind.Server
                        && routes.Contains(span.GetTagItem("url.path") as string));
                    if (span is not null) return span;
                }
                await Task.Delay(100);
            }
            throw new TimeoutException("No server span was exported.");
        }
    }

    private sealed class DelegatingExporter<T>(Action<T> onExport) : BaseExporter<T> where T : class
    {
        public override ExportResult Export(in Batch<T> batch)
        {
            foreach (var item in batch) onExport(item);
            return ExportResult.Success;
        }
    }
}
