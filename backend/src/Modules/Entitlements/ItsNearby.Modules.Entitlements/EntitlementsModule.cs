using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Entitlements;

/// <summary>Entitlements: plans, free tier, feature flags. Never affects ranking (ENT-01..02, D010, D023).</summary>
public sealed class EntitlementsModule : IModule
{
    public string Schema => "entitle";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
