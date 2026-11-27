using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Identity;

/// <summary>Identity &amp; Access: OTP login, sessions, step-up, roles, invitations, consents, deletion (ID-01..05, 03 §3.1, API-10.x).</summary>
public sealed class IdentityModule : IModule
{
    public string Schema => "identity";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
