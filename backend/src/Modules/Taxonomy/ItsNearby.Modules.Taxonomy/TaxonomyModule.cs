using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy: clusters, categories with their behaviour profiles, translations, aliases and attributes, and the
/// locality gazetteer with the service region (03 §3.3, ReqSec/08, DEC-010, ST-021). Guest APIs API-20.6, API-20.7
/// and API-20.8, plus the DEC-010 and DEC-014 additions.
/// </summary>
public sealed class TaxonomyModule : IModule
{
    public string Schema => "taxonomy";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        RegisterCatalog(services, configuration);
        services.AddSingleton<LocalityDirectory>();
    }

    /// <summary>
    /// What other modules read of the catalog: the vocabulary and the category rules, from one cached snapshot. The
    /// worker's <c>starter-listings</c> command registers this alone (ST-083), with no endpoints.
    /// </summary>
    public static void RegisterCatalog(IServiceCollection services, IConfiguration configuration)
    {
        var options = new TaxonomyOptions();
        configuration.GetSection(TaxonomyOptions.Section).Bind(options);
        options.EnsureValid();

        services.AddSingleton(options);
        // The cache reports its snapshot's age (ST-082); the hosts already have the meter factory.
        services.AddMetrics().AddSingleton<ITaxonomySource, TaxonomyStore>().AddSingleton<TaxonomyCache>();
        services.AddSingleton<ISearchVocabularySource, TaxonomySearchVocabulary>();
        services.AddSingleton<ICategoryRuleSource, CategoryRuleSource>(); // ST-060: offers' category rules
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        TaxonomyEndpoints.Map(app);
        LocationEndpoints.Map(app);
    }
}
