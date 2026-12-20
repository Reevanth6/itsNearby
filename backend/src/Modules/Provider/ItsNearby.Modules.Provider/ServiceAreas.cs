using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Provider;

/// <summary>The service-area kinds (03 §2 <c>service_areas.kind</c>, API-40.8).</summary>
public static class ServiceAreaKinds
{
    public const string Radius = "RADIUS";
    public const string Localities = "LOCALITIES";
    public const string Polygon = "POLYGON";
}

/// <summary>
/// One area of an API-40.8 request. Only the fields of its kind may be sent: a centre or any other field lands in
/// <see cref="OtherFields"/> and the request is refused, never ignored (security review ST-051 S-4).
/// </summary>
public sealed record ServiceAreaInput
{
    public string? Kind { get; init; }
    public double? RadiusKm { get; init; }
    public IReadOnlyList<Guid>? LocalityIds { get; init; }

    /// <summary>A GeoJSON Polygon or MultiPolygon (DEC-046).</summary>
    public JsonElement? Polygon { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? OtherFields { get; init; }
}

/// <summary>API-40.8: the branch's whole set of service areas, replacing the one it has.</summary>
public sealed record SetServiceAreasRequest(IReadOnlyList<ServiceAreaInput?>? Areas);

/// <summary>
/// An area as its owner reads it back: never a centre or a shape (LOC-05, no map: ADR-13). A radius names the
/// locality it is drawn around, so the client can say "about 5 km around Koramangala" (UX review §12).
/// </summary>
public sealed record ServiceAreaDto(string Kind, double? RadiusKm, IReadOnlyList<Guid>? LocalityIds,
    Guid? AroundLocalityId, IReadOnlyList<LocalityNameDto>? Localities = null, LocalityNameDto? AroundLocality = null);

/// <summary>What the set covers after clipping to Bengaluru, and whether anything was cut (DB-02.3).</summary>
public sealed record CoverageSummaryDto(bool Trimmed, double AreaKm2);

/// <summary>API-40.8's answer, with the branch's new version (also the ETag).</summary>
public sealed record BranchServiceAreasDto(IReadOnlyList<ServiceAreaDto> Areas, CoverageSummaryDto GeneralizedSummary,
    int Version);

/// <summary>The API-40.8 limits ("ServiceAreas"), provisional where 01 §4.4 says so; design §15.2.</summary>
public sealed class ServiceAreaOptions
{
    public const string Section = "ServiceAreas";

    /// <summary>01 §4.4: a radius of 1–25 km (03's 0.5 km floor is looser; the stricter rule holds).</summary>
    public double MinRadiusKm { get; set; } = 1;

    /// <summary>DB-02.2: a service-area provider's radius is at least 2 km, so its centre can't find a home.</summary>
    public double MinServiceAreaOnlyRadiusKm { get; set; } = 2;

    public double MaxRadiusKm { get; set; } = 25;

    /// <summary>01 §4.4: 1–30 localities.</summary>
    public int MaxLocalities { get; set; } = 30;

    /// <summary>API-40.8: a polygon of at most 500 positions, all rings together.</summary>
    public int MaxPolygonPositions { get; set; } = 500;

    /// <summary>LOC-05.1, architect review §11: polygons are simplified at this tolerance, in metres.</summary>
    public int SimplifyMetres { get; set; } = 500;

    /// <summary>Security review ST-051 S-4: a service-area provider's polygon covers at least this much.</summary>
    public double MinServiceAreaOnlyPolygonKm2 { get; set; } = 12;

    /// <summary>The metric projection that measures and simplifies: UTM 43N, which covers Bengaluru.</summary>
    public int MetricSrid { get; set; } = 32643;

    public static ServiceAreaOptions From(IConfiguration configuration)
    {
        var options = new ServiceAreaOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>Fails at startup, not on an owner's request, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (MinRadiusKm <= 0 || MinServiceAreaOnlyRadiusKm < MinRadiusKm || MaxRadiusKm < MinServiceAreaOnlyRadiusKm)
            throw new InvalidOperationException(
                $"{Section}: the radius bounds must be positive and MinRadiusKm ≤ MinServiceAreaOnlyRadiusKm ≤ "
                + "MaxRadiusKm.");
        if (MaxLocalities <= 0 || MaxPolygonPositions < 4 || SimplifyMetres <= 0 || MinServiceAreaOnlyPolygonKm2 <= 0
            || MetricSrid <= 0)
            throw new InvalidOperationException(
                $"{Section}: MaxLocalities, SimplifyMetres, MinServiceAreaOnlyPolygonKm2 and MetricSrid must be "
                + "positive, and a polygon needs at least 4 positions.");
    }
}
