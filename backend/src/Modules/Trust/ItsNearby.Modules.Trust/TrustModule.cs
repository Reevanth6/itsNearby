using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Trust;

/// <summary>Trust: reviews, replies, reports, moderation, appeals (REV-01..03, RPT-01..02, 03 §3.6).</summary>
public sealed class TrustModule : IModule
{
    public string Schema => "trust";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
