using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The host's own list of endpoints, for the tests that hold for every one of them: a new endpoint is in it the moment
/// it is mapped, so it can't be left out of a security test (ST-016, ST-085).
/// </summary>
internal static class ApiEndpoints
{
    public static List<RouteEndpoint> Of(AuthTestHost host) =>
        host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

    /// <summary>Whether a guest may call it.</summary>
    public static bool IsPublic(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    public static bool IsForStaff(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.RawText!.StartsWith("/v1/admin/", StringComparison.Ordinal);

    /// <summary>Its method and route as they are mapped: "GET /v1/branches/{branchId}".</summary>
    public static string Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return $"{(methods is null ? "*" : string.Join(",", methods))} {endpoint.RoutePattern.RawText}";
    }
}
