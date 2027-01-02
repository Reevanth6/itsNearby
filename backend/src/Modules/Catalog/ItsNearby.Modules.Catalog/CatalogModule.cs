using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Catalog: items, offers, price types, freshness, templates, imports (CAT-01..07, 03 §3.4). ST-060: offers of a branch
/// (API-50.3–50.6, API-50.8), through Provider's branch check and Taxonomy's category rules (ARC-02.1), with
/// <c>OfferingChanged</c> (EVT-15) and, in the worker, the expiry and purge jobs; the guest reads of public offers
/// (API-21.2, API-21.3), the profile's preview cards (<see cref="IOfferCardSource"/>) and search's rentals
/// (<see cref="IRentalCardSource"/>).
/// </summary>
public sealed class CatalogModule : IModule
{
    public string Schema => "catalog";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(CatalogOptions.From(configuration)).AddSingleton<OfferPlanner>()
            .AddSingleton<OfferEventWriter>().AddSingleton<OfferRecorder>().AddSingleton<OfferAccess>()
            .AddSingleton<OfferDependencies>().AddSingleton<OfferService>().AddSingleton<OfferCopier>()
            .AddSingleton<OfferLifecycle>()
            .AddSingleton<OfferConfirmation>().AddSingleton<PublicOfferStore>().AddSingleton<PublicOfferCards>()
            .AddSingleton<IOfferCardSource>(provider => provider.GetRequiredService<PublicOfferCards>())
            .AddSingleton<IRentalCardSource, RentalCards>();

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        OfferEndpoints.Map(app);
        PublicOfferEndpoints.Map(app);
    }

    /// <summary>
    /// The worker's part (design §8, §23.4.1): the expiry job every <c>Catalog:Expiry:IntervalMinutes</c> and the
    /// daily purge, on the <c>default</c> queue, with their settings checked here, at the worker's start. The purge
    /// reads archived branches through Provider's contract, which <c>ProviderModule.RegisterJobs</c> registers.
    /// </summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        var options = CatalogJobOptions.From(configuration);
        // TryAdd: a host that also registers the module's API services has the writer already.
        services.TryAddSingleton<OfferEventWriter>();
        services.AddSingleton(options)
            .AddSingleton<IJobHandler, OfferExpiryJob>().AddSingleton(OfferExpiryJob.ScheduleOf(options))
            .AddSingleton<IJobHandler, OfferPurgeJob>().AddSingleton(OfferPurgeJob.Schedule)
            // BUG-100: the texts that no save has read for barred words, and all of them after the list changes.
            .AddSingleton<IJobHandler>(provider => new WordCheckJob(OfferTextCheck.JobType,
                [OfferTextCheck.Offers], provider.GetRequiredService<JobScheduler>()))
            .AddSingleton(new RecurringJob(OfferTextCheck.JobType, WordCheckJob.Interval));
    }

    /// <summary>
    /// ST-115: the offers of a person's file (<see cref="IPersonalDataPart"/>), for the worker's job.
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services) =>
        services.AddSingleton<IPersonalDataPart, OffersDataPart>();
}
