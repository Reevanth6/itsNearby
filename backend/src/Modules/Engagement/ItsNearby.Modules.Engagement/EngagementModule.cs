using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Engagement;

/// <summary>
/// Engagement: saved locations, favorites, search history, availability alerts (ENG-01..04, 03 §3.7).
/// </summary>
public sealed class EngagementModule : IModule
{
    public string Schema => "engagement";

    /// <summary>The search history (ST-033): its API and, for Search, <see cref="ISearchHistory"/>.</summary>
    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var historyOptions = OptionsOf(configuration);
        services.AddSingleton(historyOptions).AddSingleton<SearchHistoryStore>()
            .AddSingleton<ISearchHistory>(provider => provider.GetRequiredService<SearchHistoryStore>());
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => SearchHistoryEndpoints.Map(app);

    /// <summary>
    /// The worker's part (ST-033): the hourly purge of search history past its retention (ARC-04.8) and the purge of
    /// a user's history when they ask for their account to be deleted (EVT-04).
    /// </summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(OptionsOf(configuration))
            .AddSingleton<IJobHandler, SearchHistoryCleanup>().AddSingleton(SearchHistoryCleanup.Schedule)
            .AddEventConsumer<SearchHistoryPurge>();
    }

    /// <summary>
    /// ST-115: the searches of a person's file (<see cref="IPersonalDataPart"/>), for the worker's job.
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services) =>
        services.AddSingleton<IPersonalDataPart, SearchesDataPart>();

    private static SearchHistoryOptions OptionsOf(IConfiguration configuration)
    {
        var options = new SearchHistoryOptions();
        configuration.GetSection(SearchHistoryOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }
}
