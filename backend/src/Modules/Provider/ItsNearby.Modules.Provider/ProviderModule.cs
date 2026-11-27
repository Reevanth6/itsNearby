using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Provider;

/// <summary>Provider registry: businesses, branches, claims, verification, hours, live status, service areas (PROV-01..07, 03 §3.2, API-40.x).</summary>
public sealed class ProviderModule : IModule
{
    public string Schema => "provider";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
