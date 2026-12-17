using System.Text;
using System.Text.Json;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A GeoJSON Polygon or MultiPolygon checked for shape before PostGIS sees it (API-40.8, DEC-046): positions
/// <c>[lon, lat]</c> in range, rings closed with at least 4 positions, and no more positions than allowed, counted as
/// they are read. The answer is rewritten with only <c>type</c> and <c>coordinates</c>, so nothing else the client
/// sent (a <c>crs</c>, a <c>bbox</c>) reaches the database. Whether the rings cross is PostGIS's check.
/// </summary>
public static class GeoJsonPolygons
{
    public const string PolygonType = "Polygon";
    public const string MultiPolygonType = "MultiPolygon";

    /// <summary>The smallest closed ring: three corners and the first again.</summary>
    private const int MinimumRingPositions = 4;

    public static Result<string> Canonical(JsonElement polygon, int maxPositions)
    {
        if (polygon.ValueKind != JsonValueKind.Object
            || !polygon.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
            || !polygon.TryGetProperty("coordinates", out var coordinates)
            || coordinates.ValueKind != JsonValueKind.Array)
            return Fail("polygon must be a GeoJSON object with type and coordinates.");
        var reader = new PositionCounter(maxPositions);
        List<JsonElement>? polygons = type.GetString() switch
        {
            PolygonType => [coordinates],
            MultiPolygonType => coordinates.EnumerateArray().ToList(),
            _ => null
        };
        if (polygons is null) return Fail("polygon.type must be Polygon or MultiPolygon.");
        if (polygons.Count == 0) return Fail("polygon.coordinates holds no polygon.");

        var json = new StringBuilder();
        json.Append("{\"type\":\"").Append(type.GetString()).Append("\",\"coordinates\":");
        if (type.GetString() == MultiPolygonType) json.Append('[');
        for (var index = 0; index < polygons.Count; index++)
        {
            if (index > 0) json.Append(',');
            if (AppendPolygon(json, polygons[index], reader) is { } problem) return Fail(problem);
        }
        if (type.GetString() == MultiPolygonType) json.Append(']');
        return Result<string>.Ok(json.Append('}').ToString());
    }

    private static string? AppendPolygon(StringBuilder json, JsonElement rings, PositionCounter reader)
    {
        if (rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() == 0)
            return "Each polygon is an array of rings.";
        json.Append('[');
        var isFirst = true;
        foreach (var ring in rings.EnumerateArray())
        {
            if (!isFirst) json.Append(',');
            isFirst = false;
            if (AppendRing(json, ring, reader) is { } problem) return problem;
        }
        json.Append(']');
        return null;
    }

    private static string? AppendRing(StringBuilder json, JsonElement ring, PositionCounter reader)
    {
        if (ring.ValueKind != JsonValueKind.Array || ring.GetArrayLength() < MinimumRingPositions)
            return $"Each ring has at least {MinimumRingPositions} positions.";
        var positions = new List<(double Lon, double Lat)>();
        foreach (var position in ring.EnumerateArray())
        {
            if (!reader.TryCount()) return $"A polygon has at most {reader.Maximum} positions.";
            if (PositionOf(position) is not { } point) return "Each position is [lon, lat], in range.";
            positions.Add(point);
        }
        if (positions[0] != positions[^1]) return "Each ring ends where it starts.";
        json.Append('[').AppendJoin(',', positions.Select(point => FormattableString.Invariant(
            $"[{point.Lon:R},{point.Lat:R}]"))).Append(']');
        return null;
    }

    private static (double Lon, double Lat)? PositionOf(JsonElement position)
    {
        if (position.ValueKind != JsonValueKind.Array || position.GetArrayLength() != 2) return null;
        if (!TryNumber(position[0], out var lon) || !TryNumber(position[1], out var lat)) return null;
        return BranchFieldRules.IsInRange(lat, lon) ? (lon, lat) : null;
    }

    // TryGetDouble, not GetDouble: a number too large for a double (1e400) is refused, not thrown.
    private static bool TryNumber(JsonElement value, out double number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number);
    }

    private static Result<string> Fail(string message) => Result<string>.Fail(ProviderErrors.Validation(message));

    /// <summary>Counts positions as they are read, so an oversized polygon stops at the limit.</summary>
    private sealed class PositionCounter(int maximum)
    {
        private int counted;

        public int Maximum => maximum;

        public bool TryCount() => ++counted <= maximum;
    }
}
