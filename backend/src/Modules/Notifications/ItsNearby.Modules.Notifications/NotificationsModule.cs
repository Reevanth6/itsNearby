using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Notifications;

/// <summary>Notifications: preferences, templates, multi-channel deliveries (NOT-01..02, 03 §3.8).</summary>
public sealed class NotificationsModule : IModule
{
    public string Schema => "notify";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }

    public void MapEndpoints(IEndpointRouteBuilder app) { }
}
