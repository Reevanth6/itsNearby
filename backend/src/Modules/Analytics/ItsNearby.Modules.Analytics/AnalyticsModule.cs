using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// Analytics: privacy-preserving event ingest and daily aggregates (ANA-01..02, 03 §3.9). Contact clicks (API-21.6,
/// ST-041) are its first events; the worker keeps the raw events' months (<see cref="EventPartitionMaintenance"/>).
/// </summary>
public sealed class AnalyticsModule : IModule
{
    public string Schema => "analytics";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(OptionsOf(configuration)).AddSingleton<ContactClickLimiter>()
            // ST-088: the web's faults, and the app's.
            .AddSingleton<ClientErrorLimiter>().AddSingleton<ClientErrorLogQuotas>().AddSingleton<KnownCalls>()
            .AddInstrumentsAtStart<ClientErrorMetrics>();

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ContactClickEndpoints.Map(app);
        ClientErrorEndpoint.Map(app);
    }

    /// <summary>The worker's part: the raw events' monthly partitions.</summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(OptionsOf(configuration))
            .AddSingleton<IJobHandler, EventPartitionMaintenance>().AddSingleton(EventPartitionMaintenance.Schedule);

    private static AnalyticsOptions OptionsOf(IConfiguration configuration)
    {
        var options = new AnalyticsOptions();
        configuration.GetSection(AnalyticsOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }
}
