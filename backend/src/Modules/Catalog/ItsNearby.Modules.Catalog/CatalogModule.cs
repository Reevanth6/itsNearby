using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Catalog: items, offers, price types, freshness, templates, imports (CAT-01..07, 03 §3.4). ST-060 slice 1: draft
/// offers for a branch (API-50.3–50.5), through Provider's branch check and Taxonomy's category rules (ARC-02.1).
/// </summary>
public sealed class CatalogModule : IModule
{
    public string Schema => "catalog";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(CatalogOptions.From(configuration)).AddSingleton<OfferPlanner>()
            .AddSingleton<OfferDependencies>().AddSingleton<OfferService>();

    public void MapEndpoints(IEndpointRouteBuilder app) => OfferEndpoints.Map(app);
}
