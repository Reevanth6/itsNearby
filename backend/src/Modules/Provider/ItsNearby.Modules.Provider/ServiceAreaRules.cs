using System.Text.Json;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>A checked area, ready to be measured and clipped (design §15.2).</summary>
public abstract record PlannedArea(string Kind);

public sealed record PlannedRadius(int RadiusMetres) : PlannedArea(ServiceAreaKinds.Radius);

public sealed record PlannedLocalities(IReadOnlyList<Guid> LocalityIds) : PlannedArea(ServiceAreaKinds.Localities);

/// <summary>A polygon as <see cref="GeoJsonPolygons.Canonical"/> rewrote it.</summary>
public sealed record PlannedPolygon(string GeoJson) : PlannedArea(ServiceAreaKinds.Polygon);

/// <summary>
/// API-40.8's request checks (01 §4.4, DB-02.2, security review ST-051 S-4): only service-area and hybrid branches
/// have areas; 1–3 areas, one of each kind at most; each area sends only its own fields, so a client can't place a
/// radius's centre; a radius within its bounds; 1–30 distinct localities; a polygon of a checked shape.
/// </summary>
public static class ServiceAreaRules
{
    private const int MaxAreas = 3;
    private const int MetresPerKm = 1000;

    public static Result<IReadOnlyList<PlannedArea>> Check(SetServiceAreasRequest request, string locationType,
        ServiceAreaOptions options)
    {
        if (locationType == LocationTypes.Storefront)
            return Fail("A storefront branch has no service areas: customers come to the shop.");
        if (request.Areas is not { Count: > 0 and <= MaxAreas } sent || sent.Any(area => area is null))
            return Fail($"areas must hold 1 to {MaxAreas} areas.");
        var areas = sent.Select(area => area!).ToList();
        if (areas.Select(area => area.Kind).Distinct().Count() != areas.Count)
            return Fail("areas may hold one area of each kind.");
        var planned = new List<PlannedArea>();
        foreach (var area in areas)
        {
            var checkedArea = CheckArea(area, locationType, options);
            if (!checkedArea.IsSuccess) return Result<IReadOnlyList<PlannedArea>>.Fail(checkedArea.Error);
            planned.Add(checkedArea.Value);
        }
        return Result<IReadOnlyList<PlannedArea>>.Ok(planned);
    }

    private static Result<PlannedArea> CheckArea(ServiceAreaInput area, string locationType, ServiceAreaOptions options)
    {
        if (area.OtherFields is { Count: > 0 } other)
            return FailArea($"An area can't have {other.Keys.First()}: the server places a radius's centre.");
        return area.Kind switch
        {
            ServiceAreaKinds.Radius when area.LocalityIds is null && area.Polygon is null =>
                RadiusOf(area.RadiusKm, locationType, options),
            ServiceAreaKinds.Localities when area.RadiusKm is null && area.Polygon is null =>
                LocalitiesOf(area.LocalityIds, options),
            ServiceAreaKinds.Polygon when area.RadiusKm is null && area.LocalityIds is null =>
                PolygonOf(area.Polygon, options),
            ServiceAreaKinds.Radius or ServiceAreaKinds.Localities or ServiceAreaKinds.Polygon =>
                FailArea($"A {area.Kind} area sends only its own field."),
            _ => FailArea("kind must be RADIUS, LOCALITIES or POLYGON.")
        };
    }

    private static Result<PlannedArea> RadiusOf(double? radiusKm, string locationType, ServiceAreaOptions options)
    {
        var minimumKm = locationType == LocationTypes.ServiceAreaOnly
            ? options.MinServiceAreaOnlyRadiusKm
            : options.MinRadiusKm;
        if (radiusKm is not { } km || km < minimumKm || km > options.MaxRadiusKm)
            return FailArea($"radiusKm must be from {minimumKm} to {options.MaxRadiusKm} for this branch.");
        return Result<PlannedArea>.Ok(new PlannedRadius((int)Math.Round(km * MetresPerKm)));
    }

    private static Result<PlannedArea> LocalitiesOf(IReadOnlyList<Guid>? localityIds, ServiceAreaOptions options)
    {
        if (localityIds is not { Count: > 0 } ids || ids.Count > options.MaxLocalities)
            return FailArea($"localityIds must hold 1 to {options.MaxLocalities} localities.");
        if (ids.Distinct().Count() != ids.Count) return FailArea("localityIds names a locality twice.");
        return Result<PlannedArea>.Ok(new PlannedLocalities(ids));
    }

    private static Result<PlannedArea> PolygonOf(JsonElement? polygon, ServiceAreaOptions options)
    {
        if (polygon is not { } shape) return FailArea("A POLYGON area needs polygon.");
        var canonical = GeoJsonPolygons.Canonical(shape, options.MaxPolygonPositions);
        return canonical.IsSuccess
            ? Result<PlannedArea>.Ok(new PlannedPolygon(canonical.Value))
            : Result<PlannedArea>.Fail(canonical.Error);
    }

    private static Result<IReadOnlyList<PlannedArea>> Fail(string message) =>
        Result<IReadOnlyList<PlannedArea>>.Fail(ProviderErrors.Validation(message));

    private static Result<PlannedArea> FailArea(string message) =>
        Result<PlannedArea>.Fail(ProviderErrors.Validation(message));
}
