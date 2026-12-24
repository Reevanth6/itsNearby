using System.Diagnostics;
using System.Reflection;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>Which process is sending (the <c>service.name</c> resource attribute).</summary>
public sealed record TelemetryHost(string ServiceName, bool IsWebHost)
{
    public static readonly TelemetryHost Api = new("itsnearby-api", IsWebHost: true);
    public static readonly TelemetryHost Worker = new("itsnearby-worker", IsWebHost: false);
}

/// <summary>
/// Telemetry for the API and the worker (ST-082 slice 1; ARC-09.1, ADR-03): JSON console logs outside Development,
/// and, once <c>Telemetry:OtlpEndpoint</c> is set, OpenTelemetry traces, metrics and logs over OTLP/HTTP.
/// </summary>
public static class TelemetryServices
{
    /// <summary>
    /// Bounded queues (architect review A-7): a full queue drops records, so telemetry never holds up a request. The
    /// host flushes them when it stops, so the worker's last records survive a deploy.
    /// </summary>
    public const int MaxQueueSize = 2048;

    public const int MaxExportBatchSize = 512;
    public const int ExportDelayMilliseconds = 5000;
    public const int ExportTimeoutMilliseconds = 10000;

    public static TelemetryOptions AddItsNearbyTelemetry(this IHostApplicationBuilder builder, TelemetryHost host)
    {
        var options = TelemetryOptions.From(builder.Configuration, builder.Environment,
            isEndpointRequiredInProduction: host.IsWebHost);
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(new UserIdHasher(options.UserIdHashKey));
        AddPrivacyCanary(builder);
        builder.Services.AddSingleton<LogRedaction>();
        // The JSON console's timestamps; the hosts register the same clock.
        builder.Services.TryAddSingleton<IClock, SystemClock>();
        if (!builder.Environment.IsDevelopment())
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(console => console.FormatterName = JsonLogFormatter.FormatterName)
                .AddConsoleFormatter<JsonLogFormatter, ConsoleFormatterOptions>();
        }
        if (options.OtlpEndpoint is { } endpoint) AddOpenTelemetry(builder, host, options, endpoint);
        return options;
    }

    private static void AddOpenTelemetry(IHostApplicationBuilder builder, TelemetryHost host, TelemetryOptions options,
        Uri endpoint)
    {
        var scopes = new LogScopeSource();
        builder.Logging.Services.AddSingleton<ILoggerProvider>(scopes);
        builder.Services.AddSingleton(scopes);
        // Started with the tracer provider below, disposed with the host.
        builder.Services.AddSingleton<ExceptionEventRedaction>();
        if (host.IsWebHost)
            builder.Services.AddSingleton<DistributedContextPropagator>(new UntrustedInboundPropagator());
        // The ASP.NET Core instrumentation re-reads the request's headers unless the propagator is W3C trace context
        // alone; with it, the request's span stays the one the propagator above started. The setting is process-wide
        // and deliberate: every host in the process wants the same one.
        Sdk.SetDefaultTextMapPropagator(new TraceContextPropagator());
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(host.ServiceName, serviceVersion: VersionOf())
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(tracing => tracing.SetSampler(new TelemetrySampler(options.TraceSampleRatio))
                .AddInstrumentation(provider => provider.GetRequiredService<ExceptionEventRedaction>())
                .AddSource(TraceContexts.SourceName)
                .AddAspNetCoreInstrumentation(aspNet => aspNet.Filter = IsTraced)
                .AddHttpClientInstrumentation()
                .AddNpgsql()
                .AddProcessor(provider => new SpanHygieneProcessor(provider.GetRequiredService<LogRedaction>()))
                .AddOtlpExporter(exporter => Configure(exporter, options, endpoint, "v1/traces")))
            .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation().AddMeter("ItsNearby.*")
                .AddOtlpExporter(exporter => Configure(exporter, options, endpoint, "v1/metrics")))
            .WithLogging(logging => logging
                    .AddProcessor(provider => new RedactingLogProcessor(provider.GetRequiredService<LogRedaction>(),
                        provider.GetRequiredService<LogScopeSource>()))
                    .AddOtlpExporter((exporter, processor) =>
                    {
                        Configure(exporter, options, endpoint, "v1/logs");
                        Bound(processor.BatchExportProcessorOptions);
                    }),
                logs =>
                {
                    // Scopes go out through the processor, redacted (A-1 (b)).
                    logs.IncludeScopes = false;
                    logs.IncludeFormattedMessage = true;
                });
    }

    /// <summary>
    /// The privacy canary's shared parts (design §11), when <c>PrivacyCanary:Marker</c> is set: its options and
    /// counters, the watch every text of a log record or a span passes on its way out, and the request key the API
    /// recognises. The worker's job is registered by the worker.
    /// </summary>
    private static void AddPrivacyCanary(IHostApplicationBuilder builder)
    {
        if (PrivacyCanaryOptions.From(builder.Configuration) is not { } canary) return;
        builder.Services.AddSingleton(canary).AddInstrumentsAtStart<PrivacyCanaryMetrics>()
            .AddSingleton<CanaryLogWatch>().AddSingleton<CanaryRequests>();
    }

    /// <summary>Health probes run every few seconds and would fill the trace quota with nothing.</summary>
    public static bool IsTraced(HttpContext context) => !context.Request.Path.StartsWithSegments("/health");

    private static void Configure(OtlpExporterOptions exporter, TelemetryOptions options, Uri endpoint, string path)
    {
        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
        exporter.Endpoint = new Uri(endpoint, path);
        exporter.TimeoutMilliseconds = ExportTimeoutMilliseconds;
        if (options.OtlpHeaders is { } headers) exporter.Headers = headers;
        Bound(exporter.BatchExportProcessorOptions);
    }

    private static void Bound<T>(BatchExportProcessorOptions<T> batch) where T : class
    {
        batch.MaxQueueSize = MaxQueueSize;
        batch.MaxExportBatchSize = MaxExportBatchSize;
        batch.ScheduledDelayMilliseconds = ExportDelayMilliseconds;
        batch.ExporterTimeoutMilliseconds = ExportTimeoutMilliseconds;
    }

    private static string VersionOf() =>
        typeof(TelemetryServices).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion;

    /// <summary>
    /// The signed-in caller's user id as a log scope (ARC-09.1); it leaves the process hashed
    /// (<see cref="LogRedaction"/>).
    /// After authentication in the pipeline. An endpoint marked <see cref="WithoutUserLogScope"/> goes without.
    /// </summary>
    public static IApplicationBuilder UseUserLogScope(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (SignedInUsers.IdOf(context.User) is not { } userId
                || context.GetEndpoint()?.Metadata.GetMetadata<NoUserLogScope>() is not null)
            {
                await next(context);
                return;
            }
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("ItsNearby.Telemetry");
            using (logger.BeginScope(new Dictionary<string, object> { ["userId"] = userId }))
                await next(context);
        });

    /// <summary>
    /// For an endpoint whose log lines must not say who it was, even when a token is sent (ST-088 security review S-4).
    /// </summary>
    public static RouteHandlerBuilder WithoutUserLogScope(this RouteHandlerBuilder endpoint) =>
        endpoint.WithMetadata(NoUserLogScope.Instance);

    private sealed class NoUserLogScope
    {
        public static readonly NoUserLogScope Instance = new();
    }
}
