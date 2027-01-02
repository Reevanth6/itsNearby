using System.Security.Cryptography;
using System.Text;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The keys for what is left of a removed starter listing (ST-083 design §9.4, rule 8), by version: a key of this
/// table alone, so that nothing else's rotation touches it. A version that stored hashes name must stay listed.
/// </summary>
public sealed class StarterRemovalKeys(IReadOnlyDictionary<short, byte[]> keys)
{
    public const string Section = "Provider:StarterListings:RemovalKeys";

    public static StarterRemovalKeys From(IConfiguration configuration) =>
        new(VersionedKeys.Read(configuration.GetSection(Section)));

    public byte[]? Find(short version) => keys.GetValueOrDefault(version);
}

/// <summary>A row of <c>provider.starter_removals</c>.</summary>
public sealed record StarterRemoval(short KeyVersion, byte[] MapIdHash, byte[][] NamePlaceHashes);

/// <summary>
/// The places staff removed, as hashes, and whether a place on the map is one of them: by its id, or, as the map may
/// draw the same shop again under a new one, by any of its names in its own rough square or one of the eight around it
/// (security review ST-083 S-3, N-2).
/// </summary>
public sealed class StarterRemovedPlaces
{
    /// <summary>
    /// A square's side in degrees: 60 m from south to north and a little more from west to east at Bengaluru's
    /// latitude, so that two points within <see cref="StarterDoubles.NearMetres"/> are in one square or in two that
    /// touch.
    /// </summary>
    private const double SquareLat = 0.00055;
    private const double SquareLon = 0.00057;

    private readonly Dictionary<short, byte[]> _keys;
    private readonly HashSet<string> _hashes;

    /// <summary>Throws when a stored version has no key: without it, removed shops would come back unnoticed.</summary>
    public StarterRemovedPlaces(IReadOnlyCollection<StarterRemoval> removals, StarterRemovalKeys keys)
    {
        _keys = removals.Select(removal => removal.KeyVersion).Distinct().ToDictionary(version => version,
            version => keys.Find(version) ?? throw new StarterMapRefusedException(
                $"{StarterRemovalKeys.Section}:{version} is missing, so removed shops can't be recognised."));
        _hashes = removals.SelectMany(removal => removal.NamePlaceHashes.Append(removal.MapIdHash))
            .Select(Convert.ToBase64String).ToHashSet(StringComparer.Ordinal);
    }

    public bool Has(MapPlaceId id) =>
        _keys.Values.Any(key => _hashes.Contains(Convert.ToBase64String(HashOf(key, id))));

    public bool Has(StarterListing listing) =>
        _keys.Values.Any(key => listing.NameKeys.Any(name => Around(listing.Lat, listing.Lon)
            .Any(square => _hashes.Contains(Convert.ToBase64String(HashOf(key, name, square))))));

    public static byte[] HashOf(byte[] key, MapPlaceId id) => Keyed(key, $"starter-map-id:{id}");

    /// <summary>One hash for a name in the listing's own square; a removal stores one for each of its names.</summary>
    public static byte[] HashOf(byte[] key, string nameKey, double lat, double lon) =>
        HashOf(key, nameKey, SquareOf(lat, lon));

    private static byte[] HashOf(byte[] key, string nameKey, (long Lat, long Lon) square) =>
        Keyed(key, $"starter-place:{square.Lat}:{square.Lon}:{nameKey}");

    private static (long Lat, long Lon) SquareOf(double lat, double lon) =>
        ((long)Math.Floor(lat / SquareLat), (long)Math.Floor(lon / SquareLon));

    private static IEnumerable<(long Lat, long Lon)> Around(double lat, double lon)
    {
        var own = SquareOf(lat, lon);
        for (var north = -1; north <= 1; north++)
            for (var east = -1; east <= 1; east++)
                yield return (own.Lat + north, own.Lon + east);
    }

    private static byte[] Keyed(byte[] key, string value) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(value));
}
