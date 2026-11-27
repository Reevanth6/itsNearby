using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Media;

/// <summary>Media and AI: signed uploads, malware scan, variants, optional AI suggestions (IMG-01..03, 03 §3.5).</summary>
public sealed class MediaModule : IModule
{
    public string Schema => "media";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
