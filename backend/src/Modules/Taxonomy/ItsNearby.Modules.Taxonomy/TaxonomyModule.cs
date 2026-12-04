using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy: clusters, categories with their behaviour profiles, translations, aliases and attributes, and
/// localities (03 §3.3, ReqSec/08, DEC-010). Guest APIs API-20.6 and API-20.7 plus the DEC-010 additions.
/// </summary>
public sealed class TaxonomyModule : IModule
{
    public string Schema => "taxonomy";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var options = new TaxonomyOptions();
        configuration.GetSection(TaxonomyOptions.Section).Bind(options);
        options.EnsureValid();

        services.AddSingleton(options);
        services.AddSingleton<ITaxonomySource, TaxonomyStore>().AddSingleton<TaxonomyCache>();
        services.AddSingleton<LocalityDirectory>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => TaxonomyEndpoints.Map(app);
}
