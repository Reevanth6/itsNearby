using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Catalog;

/// <summary>Catalog: items, offers, price types, freshness, templates, imports (CAT-01..07, 03 §3.4).</summary>
public sealed class CatalogModule : IModule
{
    public string Schema => "catalog";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
