using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Analytics;

/// <summary>Analytics: privacy-preserving event ingest and daily aggregates (ANA-01..02, 03 §3.9).</summary>
public sealed class AnalyticsModule : IModule
{
    public string Schema => "analytics";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
