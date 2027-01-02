using System.Security.Cryptography;
using System.Text.Json;

namespace ItsNearby.Modules.Provider;

/// <summary>A place's id on OpenStreetMap: node, way or relation, and its number.</summary>
public readonly record struct MapPlaceId(string Type, long Number) : IComparable<MapPlaceId>
{
    public int CompareTo(MapPlaceId other)
    {
        var byType = string.CompareOrdinal(Type, other.Type);
        return byType != 0 ? byType : Number.CompareTo(other.Number);
    }

    public override string ToString() => $"{Type}/{Number}";
}

/// <summary>
/// One place as the map has it: its point, when it was last edited, and its tags. Who edited it isn't read.
/// </summary>
public sealed record MapPlace(MapPlaceId Id, double Lat, double Lon, DateTimeOffset EditedAt,
    IReadOnlyDictionary<string, string> Tags);

/// <summary>A whole map file: its SHA-256 (lower-case hex), the map's own date and its places by id.</summary>
public sealed record StarterMap(string Sha256, DateTimeOffset MapDate, IReadOnlyList<MapPlace> Places);

/// <summary>Why a map file isn't read at all. The message names a place by its id, never by its name.</summary>
public sealed class StarterMapRefusedException(string message) : Exception(message);

/// <summary>
/// Reads the file that the query in <c>infra/starter-listings</c> gives (ST-083 design §9.2; security review S-6). It
/// is somebody else's data, so all of it is checked before any of it is used: one bad place refuses the file. The
/// bytes are read once, so what was hashed is what is read.
/// </summary>
public static class StarterMapFile
{
    public const int MaximumBytes = 64 * 1024 * 1024;
    public const int MaximumPlaces = 100_000;
    public const int MaximumTags = 200;
    public const int MaximumTextLength = 300;
    private const int MaximumDepth = 8;

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal) { "node", "way", "relation" };

    public static async Task<StarterMap> ReadAsync(string path, CancellationToken ct)
    {
        var file = new FileInfo(path);
        if (!file.Exists) throw new StarterMapRefusedException("There is no such file.");
        if (file.Length > MaximumBytes)
            throw new StarterMapRefusedException($"The file is over {MaximumBytes / 1024 / 1024} MB.");
        return Parse(await File.ReadAllBytesAsync(path, ct));
    }

    public static StarterMap Parse(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content, new JsonDocumentOptions
            {
                MaxDepth = MaximumDepth, AllowDuplicateProperties = false
            });
            return new StarterMap(Convert.ToHexStringLower(SHA256.HashData(content)), MapDateOf(document.RootElement),
                PlacesOf(document.RootElement));
        }
        catch (JsonException exception)
        {
            // Not the exception's own text: it can quote the file.
            throw new StarterMapRefusedException(
                $"The file isn't the JSON we expect, near line {exception.LineNumber + 1}.");
        }
        catch (InvalidOperationException)
        {
            // What the reader throws for half a surrogate pair, or bytes that aren't UTF-8, in a text it is asked for.
            throw new StarterMapRefusedException("The file has a text that isn't valid Unicode.");
        }
    }

    private static DateTimeOffset MapDateOf(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty("osm3s", out var about)
        && DateOf(about, "timestamp_osm_base") is { } date
            ? date
            : throw new StarterMapRefusedException("The file doesn't say how old its map is (osm3s).");

    private static List<MapPlace> PlacesOf(JsonElement root)
    {
        // The map's server adds a remark when it ran out of time or memory: the places after that are missing, and a
        // missing place ends its listing.
        if (root.TryGetProperty("remark", out _))
            throw new StarterMapRefusedException("The map's server says that the file isn't whole (remark).");
        if (!root.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Array)
            throw new StarterMapRefusedException("The file has no list of places (elements).");
        if (elements.GetArrayLength() > MaximumPlaces)
            throw new StarterMapRefusedException($"The file has over {MaximumPlaces} places.");
        var places = new SortedDictionary<MapPlaceId, MapPlace>();
        foreach (var element in elements.EnumerateArray())
        {
            var place = PlaceOf(element);
            if (!places.TryAdd(place.Id, place))
                throw new StarterMapRefusedException($"{place.Id} is in the file twice.");
        }
        return [.. places.Values];
    }

    private static MapPlace PlaceOf(JsonElement element)
    {
        var id = IdOf(element);
        // A way or a relation has its middle; a node its own point.
        var spot = element.TryGetProperty("center", out var center) ? center : element;
        if (NumberOf(spot, "lat") is not (>= -90 and <= 90 and var lat)
            || NumberOf(spot, "lon") is not (>= -180 and <= 180 and var lon))
            throw new StarterMapRefusedException($"{id} has no point.");
        if (DateOf(element, "timestamp") is not { } editedAt)
            throw new StarterMapRefusedException($"{id} doesn't say when it was last edited.");
        return new MapPlace(id, lat, lon, editedAt, TagsOf(id, element));
    }

    private static MapPlaceId IdOf(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
        && Types.Contains(type.GetString()!)
        && element.TryGetProperty("id", out var number) && number.ValueKind == JsonValueKind.Number
        && number.TryGetInt64(out var id) && id > 0
            ? new MapPlaceId(type.GetString()!, id)
            : throw new StarterMapRefusedException("A place in the file has no id.");

    private static Dictionary<string, string> TagsOf(MapPlaceId id, JsonElement element)
    {
        if (!element.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
            throw new StarterMapRefusedException($"{id} has no tags.");
        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tag in tags.EnumerateObject())
        {
            if (read.Count == MaximumTags)
                throw new StarterMapRefusedException($"{id} has over {MaximumTags} tags.");
            if (tag.Value.ValueKind != JsonValueKind.String || !IsText(tag.Name) || !IsText(tag.Value.GetString()!))
                throw new StarterMapRefusedException(
                    $"{id} has a tag that isn't a text of at most {MaximumTextLength} characters.");
            read.Add(tag.Name, tag.Value.GetString()!);
        }
        return read;
    }

    // U+FFFE and U+FFFF are no characters, and normalising a text with the first one throws.
    private static bool IsText(string text) =>
        text.Length <= MaximumTextLength && !text.AsSpan().ContainsAny('\uFFFE', '\uFFFF');

    // A number too large for a double reads as infinity, which no range above holds.
    private static double? NumberOf(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static DateTimeOffset? DateOf(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date)
            ? date.ToUniversalTime()
            : null;
}
