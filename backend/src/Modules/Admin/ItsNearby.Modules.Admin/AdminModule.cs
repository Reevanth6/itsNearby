using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Admin;

/// <summary>Admin and audit: verification/moderation consoles, append-only audit log (OPS-01, 03 §3.11).</summary>
public sealed class AdminModule : IModule
{
    public string Schema => "admin";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
