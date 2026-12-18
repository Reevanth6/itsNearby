extern alias api;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;
using ApiEntryPoint = api::Program;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-082 (security review S-13, S-21): what the API hands its trace exporter when a request reaches the database
/// through Npgsql, with the privacy canary configured. The exporter is replaced by an in-process capture after the
/// API's own processors. The tests of this collection run one at a time, and spans are matched to this test's
/// requests by their trace, as the activity listeners are process-wide.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ApiTraceExportTests(PostgresFixture database)
{
    // Letters only (test data obeys validation): a search literal Npgsql sends to Postgres.
    private const string SeededLiteral = "Seedliteralqzx";
    private const string Marker = "cnry-Tq7Wm2Xk9Rb4Lp8Zs3Vd6Hn1";
    private const string ProbePath = "/trace-canary-probe";

    [Fact]
    public async Task A_search_literal_and_the_marker_in_a_real_database_query_never_leave_in_a_span()
    {
        var spans = new List<Activity>();
        await using var factory = TracedFactory(spans);
        using var metrics = new MetricCapture(factory.Services.GetRequiredService<IMeterFactory>());

        var response = await factory.CreateClient().GetAsync(
            $"/v1/search?q={SeededLiteral}%20{Marker}&lat=12.9352&lon=77.6245&lang=en");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var server = await ServerSpanAsync(spans, "/v1/search");
        var trace = SpansOf(spans, server.TraceId);
        // The check saw its subject: the search reached Postgres, and those spans were exported.
        var databaseSpans = trace.Where(span => span.Source.Name == "Npgsql").ToList();
        Assert.NotEmpty(databaseSpans);
        // S-31: the literal is a parameter, never in the SQL, so the clean-up's own effect is asserted too.
        Assert.All(databaseSpans, span => Assert.Equal(SpanHygieneProcessor.DatabaseSpanName, span.DisplayName));
        Assert.All(trace, span => Assert.DoesNotContain(span.TagObjects, tag =>
            tag.Key is "db.query.text" or "db.statement" or "db.query.summary"));
        var exported = string.Join("\n", trace.Select(ExportedText));
        Assert.DoesNotContain(SeededLiteral, exported, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Marker, exported, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Trace)));
        Assert.Equal(0, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Log)));
    }

    [Fact]
    public async Task A_span_tag_holding_the_marker_counts_a_trace_hit_in_the_api()
    {
        // S-21: the API's own processor is given the watch, so a tag a package or our code adds is seen.
        var spans = new List<Activity>();
        await using var factory = TracedFactory(spans);
        using var metrics = new MetricCapture(factory.Services.GetRequiredService<IMeterFactory>());

        await factory.CreateClient().GetAsync(ProbePath);

        await ServerSpanAsync(spans, SpanHygieneProcessor.UnmatchedRoute, "{*path:nonfile}");
        Assert.Equal(1, metrics.Sum(PrivacyCanaryMetrics.HitsTotal, ("surface", CanarySurfaces.Trace)));
    }

    private WebApplicationFactory<ApiEntryPoint> TracedFactory(List<Activity> spans)
    {
        var factory = new DatabaseApiFactory(database.ConnectionString, new Dictionary<string, string?>
        {
            // Nothing listens there: the OTLP exporter's sends fail quietly, the capture below sees every span.
            ["Telemetry:OtlpEndpoint"] = "http://127.0.0.1:1/",
            ["Telemetry:TraceSampleRatio"] = "1",
            ["PrivacyCanary:Marker"] = Marker,
            ["PrivacyCanary:RequestKey"] = "integration-test-canary-request-key-0123456789"
        });
        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStartupFilter>(new MarkerTagStartupFilter());
            services.ConfigureOpenTelemetryTracerProvider(tracing =>
                tracing.AddProcessor(new SimpleActivityExportProcessor(new CapturingExporter(spans))));
        }));
    }

    /// <summary>Everything of a span an exporter sends that can hold text.</summary>
    private static string ExportedText(Activity span) => string.Join("\n",
        new[] { span.DisplayName, span.StatusDescription ?? "" }
            .Concat(span.TagObjects.Select(tag => $"{tag.Key}={tag.Value}"))
            .Concat(span.Events.SelectMany(spanEvent => spanEvent.Tags.Select(tag => $"{tag.Key}={tag.Value}")
                .Append(spanEvent.Name))));

    private static List<Activity> SpansOf(List<Activity> spans, ActivityTraceId traceId)
    {
        lock (spans) return spans.Where(span => span.TraceId == traceId).ToList();
    }

    /// <summary>The server span ends just after the response is sent, so it is waited for.</summary>
    private static async Task<Activity> ServerSpanAsync(List<Activity> spans, params string[] routes)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            lock (spans)
            {
                var span = spans.FirstOrDefault(span => span.Kind == ActivityKind.Server
                    && routes.Contains(span.GetTagItem("url.path") as string));
                if (span is not null) return span;
            }
            await Task.Delay(100);
        }
        throw new TimeoutException("No server span was exported.");
    }

    /// <summary>On <see cref="ProbePath"/>, tags the request's span with the marker.</summary>
    private sealed class MarkerTagStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path != ProbePath)
                {
                    await nextMiddleware(context);
                    return;
                }
                Activity.Current?.SetTag("note", $"seen {Marker}");
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            });
            next(app);
        };
    }

    private sealed class CapturingExporter(List<Activity> spans) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            lock (spans)
                foreach (var span in batch) spans.Add(span);
            return ExportResult.Success;
        }
    }
}
