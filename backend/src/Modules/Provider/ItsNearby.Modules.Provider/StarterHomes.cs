using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The signs that a place on the map may be somebody's home, or a place to stay, whatever kind it says it is (ST-083
/// design §9.4, rule 5; security review C-1, C-2, F-2, F-3). Where a person lives is never published (LOC-05), nor
/// where a women's PG is (DEC-091). A change here takes a new <see cref="StarterPlaceRules.Version"/>.
/// </summary>
public static class StarterHomes
{
    /// <summary>
    /// The tags that say so, as <c>key=value</c>. Guest houses and hostels are kinds of our own that stay out
    /// (<see cref="StarterKinds"/>).
    /// </summary>
    private static readonly HashSet<string> HomeTags = new(StringComparer.Ordinal)
    {
        "building=house", "building=apartments", "building=apartment", "building=residential", "building=detached",
        "building=semidetached_house", "building=terrace", "building=bungalow", "building=villa", "building=cabin",
        "building=hut", "building=farm", "building=dormitory", "building=hostel", "building:use=residential",
        "building:use=apartments", "tourism=apartment", "tourism=chalet", "tourism=motel", "amenity=dormitory",
        "amenity=student_accommodation", "amenity=social_facility"
    };

    private static readonly string[] HomeTagKeys =
        [.. HomeTags.Select(tag => tag.Split('=')[0]).Distinct(StringComparer.Ordinal)];

    /// <summary>Keys that say so with any value but "no".</summary>
    private static readonly string[] HomeKeys = ["residential", "social_facility"];

    /// <summary>
    /// The place has a door of its own in a block: a flat as often as an office. Not <c>addr:floor</c>, which shops
    /// carry too: over 600 of the places on the map of 2027-01-01 that come in.
    /// </summary>
    private static readonly string[] FlatKeys =
        ["addr:flat", "addr:flats", "addr:unit", "addr:door", "addr:suite", "addr:apartment"];

    /// <summary>The same, written into any other part of the address.</summary>
    private static readonly string[] AddressKeys =
        ["addr:housenumber", "addr:housename", "addr:full", "addr:street", "addr:place", "address"];

    private static readonly HashSet<string> FlatWords = new(StringComparer.Ordinal)
    {
        "flat", "flats", "unit", "apartment", "apartments", "apt", "villa", "villas", "nilaya", "nilayam"
    };

    /// <summary>A place to stay by its name, and the trades that are often run from home (design §3).</summary>
    private static readonly HashSet<string> NameWords = new(StringComparer.Ordinal)
    {
        "pg", "pgs", "hostel", "hostels", "lodge", "lodges", "lodging", "lodgings", "homestay", "homestays",
        "accommodation", "accommodations", "accomodation", "coliving", "colive", "dormitory", "dormitories", "dorm",
        "dorms", "guest", "guests", "guesthouse", "guesthouses", "boarding", "stay", "stays", "suites", "serviced",
        "serviceapartment", "serviceapartments", "bnb", "annex", "hosteller", "zolo", "zolostays", "stanza", "zostel",
        "ಪಿಜಿ", "ಹಾಸ್ಟೆಲ್", "ಲಾಡ್ಜ್", "ವಸತಿ", "ವಸತಿಗೃಹ", "ಅತಿಥಿ", "ಅತಿಥಿಗೃಹ", "ವಿದ್ಯಾರ್ಥಿನಿಲಯ", "ಪೇಯಿಂಗ್", "ಗೆಸ್ಟ್",
        "tailor", "tailors", "tailoring", "boutique", "boutiques", "beauty", "creche", "daycare", "homemade",
        "homebakes", "ಟೈಲರ್", "ಟೈಲರ್ಸ್", "ಬ್ಯೂಟಿ"
    };

    /// <summary>All the lists of these rules, for the test of <see cref="StarterPlaceRules.Version"/>.</summary>
    internal static IEnumerable<string> Lists => HomeTags.Concat(HomeKeys.Select(key => $"{key}=*")).Concat(FlatKeys)
        .Concat(AddressKeys.SelectMany(key => FlatWords.Select(word => $"{key}:{word}")))
        .Concat(NameWords.Select(word => $"home:{word}"));

    /// <summary>Whether the map draws the place as a home, or gives it a flat's address.</summary>
    public static bool IsDrawnAsOne(IReadOnlyDictionary<string, string> tags) =>
        FlatKeys.Any(tags.ContainsKey)
        || HomeTagKeys.Any(key => StarterKinds.ValuesOf(tags, key).Any(value => HomeTags.Contains($"{key}={value}")))
        || HomeKeys.Any(key => StarterKinds.ValuesOf(tags, key).Any(value => value != "no"))
        || AddressKeys.Any(key => tags.TryGetValue(key, out var address)
                                  && BarredWords.LetterWordsOf(address).Any(FlatWords.Contains));

    /// <summary>
    /// Whether the name says so, in one word or in two that stand together: "PG1", "P.G.", "Co Living". On the map of
    /// 2027-01-01 that knows about seven in ten of the stays: many have a plain name, so the walk past the places
    /// (design §6) is still needed.
    /// </summary>
    public static bool IsNamedAsOne(string name)
    {
        var words = BarredWords.LetterWordsOf(name).ToList();
        return words.Concat(words.Zip(words.Skip(1), (word, next) => word + next)).Any(NameWords.Contains);
    }
}
