using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Catalog: items, offers, price types, freshness, templates, imports (CAT-01..07, 03 §3.4). ST-060: offers of a branch
/// (API-50.3–50.6, API-50.8), through Provider's branch check and Taxonomy's category rules (ARC-02.1), with
/// <c>OfferingChanged</c> (EVT-15) and, in the worker, the expiry and purge jobs.
/// </summary>
public sealed class CatalogModule : IModule
{
    public string Schema => "catalog";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(CatalogOptions.From(configuration)).AddSingleton<OfferPlanner>()
            .AddSingleton<OfferEventWriter>().AddSingleton<OfferRecorder>().AddSingleton<OfferAccess>()
            .AddSingleton<OfferDependencies>().AddSingleton<OfferService>().AddSingleton<OfferLifecycle>()
            .AddSingleton<OfferConfirmation>();

    public void MapEndpoints(IEndpointRouteBuilder app) => OfferEndpoints.Map(app);

    /// <summary>
    /// The worker's part (design §8, §23.4.1): the expiry job every <c>Catalog:Expiry:IntervalMinutes</c> and the
    /// daily purge, on the <c>default</c> queue, with their settings checked here, at the worker's start. The purge
    /// reads archived branches through Provider's contract, which <c>ProviderModule.RegisterJobs</c> registers.
    /// </summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        var options = CatalogJobOptions.From(configuration);
        services.AddSingleton(options).AddSingleton<OfferEventWriter>()
            .AddSingleton<IJobHandler, OfferExpiryJob>().AddSingleton(OfferExpiryJob.ScheduleOf(options))
            .AddSingleton<IJobHandler, OfferPurgeJob>().AddSingleton(OfferPurgeJob.Schedule);
    }
}
