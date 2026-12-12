using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider registry: businesses, branches, claims, verification, hours, live status, service areas (PROV-01..07,
/// 03 §3.2, API-40.x): the public profiles (ST-040, API-21.1, API-21.4), with category and locality names from
/// Taxonomy's contract (ARC-02.1), and business drafts and claims (ST-050).
/// </summary>
public sealed class ProviderModule : IModule
{
    public string Schema => "provider";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ProfileStore>().AddSingleton<BusinessDraftService>().AddSingleton<ClaimService>()
            .AddSingleton<DuplicateCheckLimiter>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ProfileEndpoints.Map(app);
        ProviderEndpoints.Map(app);
    }
}
