using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Search;

/// <summary>Search: query parsing, EN/KN/translit matching, geo radius ladder, relevance ranking via ISearchService (SRCH-01..08, ADR-05).</summary>
public sealed class SearchModule : IModule
{
    public string Schema => "search";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
