using System.Security.Cryptography;
using System.Text;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>Places, a catalog and keys for the starter listings' tests (ST-083). The shops are made up.</summary>
internal static class StarterTestKit
{
    public const double Lat = 12.9352, Lon = 77.6245;

    public static readonly DateTimeOffset Edited = new(2025, 6, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Every category the kinds name, open but for the banks' (DEC-078), less the hidden ones.</summary>
    public static StarterCatalog Catalog(string[]? hidden = null, string[]? closed = null)
    {
        var freshness = TestVocabulary.DefaultFreshness;
        var slugs = StarterKinds.All.Values.Select(kind => kind.CategorySlug).Distinct()
            .Except(hidden ?? []).ToList();
        var closedIds = new[] { "banks-atms" }.Concat(closed ?? []).Select(CategoryId).ToHashSet();
        var ids = slugs.Select(CategoryId).ToHashSet();
        return new StarterCatalog(
            new SearchVocabulary([.. slugs.Select(slug =>
                new VocabularyCategory(CategoryId(slug), CategoryKinds.Mixed, slug, null, [], null, freshness)
                {
                    Slug = slug
                })], [], [], freshness),
            new CategoryRuleBook(id => ids.Contains(id)
                ? new CategoryRules(id, "A category", CategoryKinds.Mixed, [], false, false, false, false,
                    closedIds.Contains(id), [], freshness)
                : null, freshness));
    }

    public static Guid CategoryId(string slug) => new(MD5.HashData(Encoding.UTF8.GetBytes(slug)));

    public static MapPlaceId Node(long number) => new("node", number);

    /// <summary>A bakery called Asha, with these tags beside or instead ("" takes one away).</summary>
    public static MapPlace Place(params (string Key, string Value)[] tags)
    {
        var all = new Dictionary<string, string> { ["shop"] = "bakery", ["name"] = "Asha Bakery" };
        foreach (var (key, value) in tags)
            if (value.Length == 0) all.Remove(key);
            else all[key] = value;
        return new MapPlace(Node(1), Lat, Lon, Edited, all);
    }

    public static StarterListing Listing(string name = "Asha Bakery", double lat = Lat, double lon = Lon,
        string category = "bakery", string? nameKn = null, string? street = null) =>
        new(name, nameKn, street, CategoryId(category), lat, lon,
            [.. new[] { name, nameKn ?? "" }.Select(StarterNames.KeyOf).Where(key => key.Length > 0)]);

    public static byte[] Key(byte filler) => [.. Enumerable.Repeat(filler, 32)];

    public static StarterRemovalKeys Keys(params short[] versions) =>
        new(versions.ToDictionary(version => version, version => Key((byte)version)));

    /// <summary>What a removal leaves of a listing, under the key of that version.</summary>
    public static StarterRemoval Removal(MapPlaceId id, StarterListing listing, short version = 1)
    {
        var key = Key((byte)version);
        return new StarterRemoval(version, StarterRemovedPlaces.HashOf(key, id),
            [.. listing.NameKeys.Select(name => StarterRemovedPlaces.HashOf(key, name, listing.Lat, listing.Lon))]);
    }
}
