using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Engagement;

/// <summary>Engagement: saved locations, favorites, search history, availability alerts (ENG-01..04, 03 §3.7).</summary>
public sealed class EngagementModule : IModule
{
    public string Schema => "engagement";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
