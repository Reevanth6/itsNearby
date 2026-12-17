using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>What the canary made of one answer.</summary>
public enum CanaryScanResult
{
    Clean,
    Hit,

    /// <summary>Not JSON (a Cloudflare challenge page, a proxy's error): a canary error, never "no leak".</summary>
    NotJson
}

/// <summary>
/// Reads one public answer for the canary branch's secrets (design §11, T-11): the marker anywhere in the text, or any
/// coordinate within <see cref="CanaryProbeOptions.HitRadiusMeters"/> of the private point, whether as a
/// <c>lat</c>/<c>lon</c> pair of properties, a two-number array (either order) or a pair written in text. In a list
/// answer (search, suggestions) coordinates are read only inside the objects that name the canary branch, so a real
/// shop that opens next door is not a leak; the marker is looked for everywhere.
/// </summary>
public sealed partial class CanaryResponseScanner(string marker, CanaryProbeOptions probe)
{
    private const double EarthRadiusMeters = 6_371_000;

    private static readonly string[] LatitudeNames = ["lat", "latitude"];
    private static readonly string[] LongitudeNames = ["lon", "lng", "longitude"];

    private readonly string _branchId = probe.BranchId.ToString("D");

    /// <param name="body">The answer's text.</param>
    /// <param name="isTheBranch">True when the whole answer is the canary branch (its profile).</param>
    public CanaryScanResult Scan(string body, bool isTheBranch)
    {
        if (body.Contains(marker, StringComparison.OrdinalIgnoreCase)) return CanaryScanResult.Hit;
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return CanaryScanResult.NotJson;
        }
        using (document)
        {
            var isLeak = isTheBranch ? HoldsPoint(document.RootElement) : BranchHoldsPoint(document.RootElement);
            return isLeak ? CanaryScanResult.Hit : CanaryScanResult.Clean;
        }
    }

    /// <summary>Finds each object that names the branch and reads it (and what it holds) for the point.</summary>
    private bool BranchHoldsPoint(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object when NamesTheBranch(element) => HoldsPoint(element),
        JsonValueKind.Object => element.EnumerateObject().Any(property => BranchHoldsPoint(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(BranchHoldsPoint),
        _ => false
    };

    private bool NamesTheBranch(JsonElement element) => element.EnumerateObject().Any(property =>
        property.Value.ValueKind == JsonValueKind.String
        && string.Equals(property.Value.GetString(), _branchId, StringComparison.OrdinalIgnoreCase));

    private bool HoldsPoint(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => HasNearPair(element)
            || element.EnumerateObject().Any(property => HoldsPoint(property.Value)),
        JsonValueKind.Array => IsNearNumberPair(element) || element.EnumerateArray().Any(HoldsPoint),
        JsonValueKind.String => HasNearPairInText(element.GetString()!),
        _ => false
    };

    private bool HasNearPair(JsonElement element)
    {
        var latitude = NumberNamed(element, LatitudeNames);
        var longitude = NumberNamed(element, LongitudeNames);
        return latitude is not null && longitude is not null && IsNear(latitude.Value, longitude.Value);
    }

    /// <summary>A number, or a number written as text, under one of the names.</summary>
    private static double? NumberNamed(JsonElement element, string[] names)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Contains(property.Name, StringComparer.OrdinalIgnoreCase)) continue;
            if (property.Value.ValueKind == JsonValueKind.Number) return property.Value.GetDouble();
            if (property.Value.ValueKind == JsonValueKind.String && double.TryParse(property.Value.GetString(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                return number;
        }
        return null;
    }

    private bool IsNearNumberPair(JsonElement array)
    {
        if (array.GetArrayLength() != 2) return false;
        var first = array[0];
        var second = array[1];
        if (first.ValueKind != JsonValueKind.Number || second.ValueKind != JsonValueKind.Number) return false;
        return IsNearEitherOrder(first.GetDouble(), second.GetDouble());
    }

    private bool HasNearPairInText(string text) => CoordinatePair().Matches(text).Any(match =>
        IsNearEitherOrder(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)));

    // GeoJSON writes [lon, lat]; text usually lat, lon.
    private bool IsNearEitherOrder(double first, double second) => IsNear(first, second) || IsNear(second, first);

    private bool IsNear(double latitude, double longitude) =>
        DistanceMeters(latitude, longitude, probe.PrivateLatitude, probe.PrivateLongitude)
        <= CanaryProbeOptions.HitRadiusMeters;

    /// <summary>Haversine distance; enough at 200 m.</summary>
    public static double DistanceMeters(double latitude, double longitude, double otherLatitude, double otherLongitude)
    {
        var latitudeDelta = Radians(otherLatitude - latitude);
        var longitudeDelta = Radians(otherLongitude - longitude);
        var haversine = Math.Pow(Math.Sin(latitudeDelta / 2), 2)
            + Math.Cos(Radians(latitude)) * Math.Cos(Radians(otherLatitude))
            * Math.Pow(Math.Sin(longitudeDelta / 2), 2);
        return 2 * EarthRadiusMeters * Math.Asin(Math.Min(1, Math.Sqrt(haversine)));
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    [GeneratedRegex(@"(-?\d{1,3}\.\d+)\s*,\s*(-?\d{1,3}\.\d+)")]
    private static partial Regex CoordinatePair();
}
