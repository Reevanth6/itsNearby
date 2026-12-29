using System.Net;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Guest location endpoints (ST-021): reverse geocoding (API-20.8, LOC-01.6) and the web approximate area
/// (LOC-01.7, DEC-014). Answers depend on the caller's point or IP address, so they are never cached
/// (<c>Cache-Control: no-store</c>), and neither the point nor the address is stored or logged (LOC-01.4).
/// </summary>
public static class LocationEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // Guest endpoints (ID-01.1) opt in one by one; never on the group, or every later /v1 endpoint is public.
        var group = app.MapGroup("/v1/geocode").WithTags("Location").AddEndpointFilter(AddNoStoreAsync);

        group.MapGet("/reverse", ReverseGeocodeAsync).WithName("ReverseGeocode").AllowAnonymous()
            .Produces<ReverseGeocodeResponse>().ProducesProblem(StatusCodes.Status400BadRequest);
        group.MapGet("/approximate-area", GetApproximateAreaAsync).WithName("GetApproximateArea").AllowAnonymous()
            .Produces<ApproximateAreaResponse>();
    }

    /// <summary>
    /// API-20.8: the locality a device point is in or nearest to, inside the service region (LOC-01.6); outside it,
    /// the nearest area that is served.
    /// </summary>
    private static async Task<IResult> ReverseGeocodeAsync(double? lat, double? lon, string? lang,
        HttpContext context, LocalityDirectory localities)
    {
        if (lat is not (>= -90 and <= 90) || lon is not (>= -180 and <= 180))
            return Problems.ToResult(context, LocationErrors.PointOutOfRange);

        var point = new Coordinates(lat.Value, lon.Value);
        var nearest = await localities.FindNearestAsync(point, Locale(lang), isBroadAreaOnly: false,
            context.RequestAborted);
        var served = nearest.IsInServiceRegion
            ? null
            : await localities.FindNearestServedAreaAsync(point, Locale(lang), context.RequestAborted);
        return Results.Ok(new ReverseGeocodeResponse(nearest.Locality?.Id, nearest.Locality?.Name,
            nearest.IsInServiceRegion, served));
    }

    /// <summary>
    /// LOC-01.7: the suburb or town nearest where the request's IP address is, inside Bengaluru; else no locality.
    /// The web and the phone call it while the user has chosen nothing; with no locality there is no origin and the
    /// client asks for an area (owner, DEC-016).
    /// </summary>
    private static async Task<IResult> GetApproximateAreaAsync(string? lang, HttpContext context,
        IIpGeolocator geolocator, LocalityDirectory localities)
    {
        var location = context.Connection.RemoteIpAddress is { } ipAddress
            ? await geolocator.LookupAsync(Normalized(ipAddress), context.RequestAborted)
            : null;
        if (location?.Point is not { } point) return Results.Ok(new ApproximateAreaResponse(null, null));

        var nearest = await localities.FindNearestAsync(new Coordinates(point.Lat, point.Lon), Locale(lang),
            isBroadAreaOnly: true, context.RequestAborted);
        return Results.Ok(nearest.Locality is { } locality
            ? new ApproximateAreaResponse(locality, location.Attribution)
            : new ApproximateAreaResponse(null, null));
    }

    /// <summary>A dual-stack server sees IPv4 clients as ::ffff:a.b.c.d; IP databases key them as a.b.c.d.</summary>
    private static IPAddress Normalized(IPAddress ipAddress) =>
        ipAddress.IsIPv4MappedToIPv6 ? ipAddress.MapToIPv4() : ipAddress;

    private static string Locale(string? lang) => lang == "kn" ? "kn" : "en";

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}

/// <summary>Errors for the location endpoints (03 §4.2 codes).</summary>
public static class LocationErrors
{
    public static readonly Error PointOutOfRange = new(ErrorCodes.ValidationFailed,
        "lat must be between -90 and 90 and lon between -180 and 180.", 400);
}
