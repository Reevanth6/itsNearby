using ItsNearby.Infrastructure;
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

    /// <summary>The API's search services: query understanding (ST-031) so far.</summary>
    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var queryOptions = new SearchQueryOptions();
        configuration.GetSection(SearchQueryOptions.Section).Bind(queryOptions);
        queryOptions.EnsureValid();
        services.AddSingleton(queryOptions).AddSingleton<QueryVocabularyCache>().AddSingleton<QueryInterpreter>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) { }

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
}
