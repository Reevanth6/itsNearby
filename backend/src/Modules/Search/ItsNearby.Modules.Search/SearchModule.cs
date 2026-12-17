using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Search: query parsing, EN/KN/translit matching, geo radius ladder, relevance ranking via ISearchService
/// (SRCH-01..08, ADR-05).
/// </summary>
public sealed class SearchModule : IModule
{
    public string Schema => "search";

    /// <summary>
    /// The API's search: query understanding (ST-031), <c>GET /v1/search</c> (ST-032) and its suggestions (ST-033;
    /// recent searches come from Engagement's <c>ISearchHistory</c>). The vocabulary is prepared at startup and the API
    /// is not ready until it is (<see cref="QueryVocabularyWarmup"/>).
    /// </summary>
    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ContactViewers.Register(services, configuration);
        var queryOptions = new SearchQueryOptions();
        configuration.GetSection(SearchQueryOptions.Section).Bind(queryOptions);
        queryOptions.EnsureValid();
        var searchOptions = new SearchOptions();
        configuration.GetSection(SearchOptions.Section).Bind(searchOptions);
        searchOptions.EnsureValid();
        services.AddInstrumentsAtStart<SearchMetrics>();
        services.AddSingleton(queryOptions).AddSingleton(searchOptions).AddSingleton<QueryVocabularyCache>()
            .AddSingleton<QueryInterpreter>().AddSingleton<SearchTokens>().AddSingleton<SearchRanker>()
            .AddSingleton<SearchResults>().AddSingleton<BestEffortWriter>().AddSingleton<QueryInterpretationLog>()
            .AddSingleton<SearchCollaborators>()
            .AddSingleton<ISearchDocumentStore, PostgresSearchDocumentStore>().AddSingleton<CandidateFinder>()
            .AddSingleton<ISearchService, SearchService>().AddSingleton<SearchRequestReader>()
            .AddSingleton<RecentSearchSuggestions>().AddSingleton<SearchSuggester>()
            .AddSingleton<SearchHistoryRecorder>().AddSingleton<ZeroResultLog>().AddSingleton<SearchedNameCounter>()
            .AddSingleton<ZeroResultReport>()
            .AddSingleton<QueryVocabularyWarmup>()
            .AddSingleton<IReadinessCheck>(provider => provider.GetRequiredService<QueryVocabularyWarmup>())
            .AddHostedService(provider => provider.GetRequiredService<QueryVocabularyWarmup>())
            .AddHostedService<SearchSecretsGuard>();
        services.AddSingleton(SitemapOptionsOf(configuration)).AddSingleton<SitemapPairReader>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        SearchEndpoints.Map(app);
        SearchAdminEndpoints.Map(app);
        SitemapPairEndpoints.Map(app);
    }

    /// <summary>
    /// The worker's search indexing (ST-030, DEC-018): the indexer, which consumes outbox events on the search-index
    /// queue, and its category reindex and rebuild jobs.
    /// </summary>
    public static void RegisterIndexing(IServiceCollection services, IConfiguration configuration)
    {
        var options = new SearchIndexingOptions();
        configuration.GetSection(SearchIndexingOptions.Section).Bind(options);
        options.EnsureValid();
        // ST-051 and ST-060 add the branch and offer sources here: AddSingleton<ISearchDocumentSource, …>().
        services.AddSingleton(options).AddSingleton<SearchDocumentWriter>()
            .AddSingleton<IJobHandler, CategoryReindexJob>().AddSingleton<IJobHandler, SearchRebuildJob>()
            .AddEventConsumer<SearchIndexer>();
    }

    /// <summary>
    /// ST-040 slice 2: the worker's daily refresh of <c>search.branch_availability</c>, the open-now and live-status
    /// filters' rows. The worker registers Provider's <c>IBranchAvailabilitySource</c> beside it.
    /// </summary>
    public static void RegisterAvailability(IServiceCollection services, IConfiguration configuration)
    {
        var options = new BranchAvailabilityOptions();
        configuration.GetSection(BranchAvailabilityOptions.Section).Bind(options);
        options.EnsureValid();
        services.AddSingleton(options).AddSingleton<BranchAvailabilityWriter>()
            .AddSingleton<BranchAvailabilityDependencies>()
            .AddSingleton<IJobHandler, BranchAvailabilityRefreshJob>()
            .AddSingleton(BranchAvailabilityRefreshJob.Schedule);
    }

    /// <summary>ST-042: the worker's daily count of the sitemap's category × locality pairs.</summary>
    public static void RegisterSitemap(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(SitemapOptionsOf(configuration))
            .AddSingleton<IJobHandler, SitemapPairRefreshJob>().AddSingleton(SitemapPairRefreshJob.Schedule);

    private static SitemapPairOptions SitemapOptionsOf(IConfiguration configuration)
    {
        var options = new SitemapPairOptions();
        configuration.GetSection(SitemapPairOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>
    /// ARC-04.8: the worker's hourly purge of interpretation samples (ST-032) and zero-result counts (ST-033) past
    /// their retention.
    /// </summary>
    public static void RegisterRetention(IServiceCollection services, IConfiguration configuration)
    {
        var retention = new SearchRetentionOptions();
        configuration.GetSection(SearchRetentionOptions.Section).Bind(retention);
        retention.EnsureValid();
        services.AddSingleton(retention)
            .AddSingleton<IJobHandler, SearchRetentionCleanup>().AddSingleton(SearchRetentionCleanup.Schedule);
    }
}
