using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure;

/// <summary>
/// A module of the modular monolith (ARC-02). Each module owns one Postgres schema,
/// registers its own services and maps its own Minimal API endpoint group.
/// </summary>
public interface IModule
{
    /// <summary>Postgres schema owned by this module (ARC-02.2).</summary>
    string Schema { get; }
    void RegisterServices(IServiceCollection services, IConfiguration configuration);
    void MapEndpoints(IEndpointRouteBuilder app);
}
