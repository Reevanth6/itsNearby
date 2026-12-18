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
    NotJson,

    /// <summary>
    /// JSON without what the check reads (the branch absent from a profile or a search, a suggestions answer without
    /// its list): a canary error, never "no leak" (security review S-22).
    /// </summary>
    SubjectMissing
}

/// <summary>Which public answer is read, and so what it must hold for a clean result to mean anything.</summary>
public enum CanaryAnswer
{
    /// <summary>The branch's profile: the whole answer is the branch, and names it.</summary>
    Profile,

    /// <summary>A search near the branch: at least one object names it.</summary>
    Search,

    /// <summary>
    /// Suggestions for the branch's search text: a list of categories, brands, localities and recent searches
    /// (API-20.2), which never names a branch, so only the marker can be read; the answer must hold that list.
    /// </summary>
    Suggestions
}

/// <summary>
/// Reads one public answer for the canary branch's secrets (design §11, T-11, LOC-05): the marker anywhere in the
/// text; any coordinate within <see cref="CanaryProbeOptions.HitRadiusMeters"/> of the private point, whether as a
/// <c>lat</c>/<c>lon</c> pair of properties, a two-number array (either order) or a pair written in text (a comma or
/// a space between, so WKT's <c>POINT(lon lat)</c> too); and any property whose name holds <c>distance</c>, as a
/// SERVICE_AREA_ONLY branch has none (LOC-05.1) and one from a known origin gives its point away (security review
/// S-23, S-28). In a search answer coordinates and distances are read
/// only inside the objects that name the canary branch, so a real shop that opens next door is not a leak; the marker
/// is looked for everywhere. An answer without what the check reads is <see cref="CanaryScanResult.SubjectMissing"/>.
/// </summary>
public sealed partial class CanaryResponseScanner(string marker, CanaryProbeOptions probe)
{
    private const double EarthRadiusMeters = 6_371_000;
    private const string DistanceName = "distance";
    private const string SuggestionsList = "suggestions";

    private static readonly string[] LatitudeNames = ["lat", "latitude"];
    private static readonly string[] LongitudeNames = ["lon", "lng", "longitude"];

    private readonly string _branchId = probe.BranchId.ToString("D");

    /// <param name="body">The answer's text.</param>
    /// <param name="answer">Which answer it is.</param>
    public CanaryScanResult Scan(string body, CanaryAnswer answer)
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
            var root = document.RootElement;
            // A profile is read whole: a distance or a point anywhere in it counts, even in nested content added
            // later (LOC-05.1 fails closed); the real-type test shows such a field the day it is added.
            return answer switch
            {
                CanaryAnswer.Profile => Read(IsBranch(root) ? [root] : []),
                CanaryAnswer.Search => Read(BranchObjectsIn(root).ToList()),
                _ => HoldsSuggestionsList(root) ? CanaryScanResult.Clean : CanaryScanResult.SubjectMissing
            };
        }
    }

    private CanaryScanResult Read(IReadOnlyList<JsonElement> branchObjects)
    {
        if (branchObjects.Count == 0) return CanaryScanResult.SubjectMissing;
        return branchObjects.Any(branch => HoldsPoint(branch) || HoldsDistance(branch))
            ? CanaryScanResult.Hit
            : CanaryScanResult.Clean;
    }

    /// <summary>Each object that names the branch, outermost first; what it holds is read with it.</summary>
    private IEnumerable<JsonElement> BranchObjectsIn(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object when IsBranch(element) => [element],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => BranchObjectsIn(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(BranchObjectsIn),
        _ => []
    };

    /// <summary>An object with a text property that is the branch's id, whatever the property is called.</summary>
    private bool IsBranch(JsonElement element) => element.ValueKind == JsonValueKind.Object
        && element.EnumerateObject().Any(property => property.Value.ValueKind == JsonValueKind.String
            && string.Equals(property.Value.GetString(), _branchId, StringComparison.OrdinalIgnoreCase));

    private static bool HoldsSuggestionsList(JsonElement root) => root.ValueKind == JsonValueKind.Object
        && root.EnumerateObject().Any(property => property.NameEquals(SuggestionsList)
            && property.Value.ValueKind == JsonValueKind.Array);

    /// <summary>
    /// Any property whose name holds <c>distance</c> (<c>distanceKm</c>, <c>approxDistance</c>), whatever its value,
    /// here or in what this holds (security review S-28).
    /// </summary>
    private static bool HoldsDistance(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Any(property =>
            property.Name.Contains(DistanceName, StringComparison.OrdinalIgnoreCase)
            || HoldsDistance(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(HoldsDistance),
        _ => false
    };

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

    [GeneratedRegex(@"(-?\d{1,3}\.\d+)\s*[,\s]\s*(-?\d{1,3}\.\d+)")]
    private static partial Regex CoordinatePair();
}
