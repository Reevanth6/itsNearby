using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>Why a place has no listing (ST-083 design §9.4): the code kept in <c>provider.starter_places</c>.</summary>
public static class StarterRules
{
    public const string TooOld = "TOO_OLD";
    public const string BarredKind = "BARRED_KIND";
    public const string NotAnAllowedKind = "NOT_AN_ALLOWED_KIND";
    public const string ClosedCategory = "CLOSED_CATEGORY";
    public const string MaybeAHome = "MAYBE_A_HOME";
    public const string UnusableName = "UNUSABLE_NAME";
    public const string BarredWord = "BARRED_WORD";
    public const string OutsideRegion = "OUTSIDE_REGION";
    public const string Double = "DOUBLE";

    /// <summary>For a listing whose place the newest map no longer has.</summary>
    public const string LeftTheMap = "LEFT_THE_MAP";

    /// <summary>For a listing that still stands although staff removed its place.</summary>
    public const string Removed = "REMOVED";
}

/// <summary>
/// What a place would be shown as. <paramref name="NameKeys"/> are all its names as <see cref="StarterNames.KeyOf"/>
/// writes them, for finding doubles.
/// </summary>
public sealed record StarterListing(string Name, string? NameKn, string? Street, Guid CategoryId, double Lat,
    double Lon, IReadOnlyList<string> NameKeys);

/// <summary>A place's listing, or the rule that leaves it out: exactly one of the two.</summary>
public sealed record StarterVerdict(StarterListing? Listing, string? Rule)
{
    public static StarterVerdict Taken(StarterListing listing) => new(listing, null);

    public static StarterVerdict LeftOut(string rule) => new(null, rule);
}

/// <summary>The catalog as the rules ask it: a kind's category, and whether we may list a place in it now.</summary>
public sealed class StarterCatalog
{
    private readonly Dictionary<string, Guid> _visible;
    private readonly CategoryRuleBook _rules;
    private readonly HashSet<Guid> _directoryEntries;

    public StarterCatalog(SearchVocabulary vocabulary, CategoryRuleBook rules)
    {
        _visible = vocabulary.Categories.ToDictionary(category => category.Slug, category => category.Id,
            StringComparer.Ordinal);
        _rules = rules;
        _directoryEntries = StarterKinds.All.Values.Where(kind => kind.IsDirectoryEntry)
            .Select(kind => _visible.GetValueOrDefault(kind.CategorySlug)).ToHashSet();
    }

    /// <summary>The kind's category, or null when nothing can be listed in it now.</summary>
    public Guid? OpenCategoryOf(StarterKind kind) =>
        _visible.TryGetValue(kind.CategorySlug, out var id) && IsOpen(id) ? id : null;

    /// <summary>
    /// Whether the category is visible and open to businesses (DEC-078). Banks are open to us and to nobody else:
    /// no business enters that category, we list them ourselves.
    /// </summary>
    public bool IsOpen(Guid categoryId) =>
        _rules.Find(categoryId) is { } category
        && (!category.IsClosedToBusinesses || _directoryEntries.Contains(categoryId));
}

/// <summary>
/// The rules that need the place alone (ST-083 design §9.4, in its order; the first that applies decides). Whether it
/// lies in our region and whether it is a double need other data: <see cref="StarterPlanner"/> asks those next.
/// </summary>
public static class StarterPlaceRules
{
    /// <summary>
    /// Goes up with each change to these rules, <see cref="StarterKinds"/>, <see cref="StarterHomes"/>,
    /// <see cref="StarterStreets"/> or <see cref="BarredWords"/>: the listings that an older version let in must be
    /// read again before they are shown.
    /// </summary>
    public const int Version = 1;

    /// <summary>A place nobody has edited since may have closed long ago (the owner's choice, DEC-124).</summary>
    public static readonly DateTimeOffset EditedSince = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Words that name a closed or regulated kind, when the map's kind doesn't say so (L-42, L-67).</summary>
    private static readonly HashSet<string> ClosedKindWords = new(StringComparer.Ordinal)
    {
        "advocate", "advocates", "lawyer", "lawyers", "notary", "chartered", "finance", "financial", "insurance",
        "loan", "loans", "chit", "credit", "capital", "bankers", "pawn", "pawnbroker", "pawnbrokers",
        "clinic", "clinics", "polyclinic", "hospital", "hospitals", "dr", "doctor", "doctors", "dental", "dentist",
        "dentists", "physiotherapy", "transplant", "lab", "labs", "diagnostic", "diagnostics", "therapy", "scan",
        "sonography", "fertility", "ivf", "massage", "spa", "acid", "pesticide", "pesticides",
        "ವಕೀಲ", "ವಕೀಲರು", "ನೋಟರಿ", "ಫೈನಾನ್ಸ್", "ಕ್ಲಿನಿಕ್", "ಆಸ್ಪತ್ರೆ", "ಡಾ", "ಡಾಕ್ಟರ್", "ಲ್ಯಾಬ್", "ಮಸಾಜ್", "ಸ್ಪಾ"
    };

    /// <summary>Of those, what a trade's own name says: a bank is a small finance bank, a vet has a clinic.</summary>
    private static readonly Dictionary<string, string[]> UsualWords = new(StringComparer.Ordinal)
    {
        ["banks-atms"] = ["chartered", "finance", "ಫೈನಾನ್ಸ್"],
        ["veterinary-clinics"] = ["clinic", "clinics", "polyclinic", "hospital", "hospitals", "ಕ್ಲಿನಿಕ್", "ಆಸ್ಪತ್ರೆ"]
    };

    private static readonly Dictionary<string, HashSet<string>> ClosedWordsOfTrade = UsualWords.ToDictionary(
        trade => trade.Key, trade => ClosedKindWords.Except(trade.Value).ToHashSet(StringComparer.Ordinal),
        StringComparer.Ordinal);

    /// <summary>
    /// The map's keys for what a place is or sells. Their values are read as words too, as the map has values that no
    /// list of ours names: "Hookah_Cafe", "gun_dealers".
    /// </summary>
    private static readonly string[] TradeKeys =
        ["shop", "craft", "amenity", "office", "leisure", "tourism", "club", "cuisine"];

    /// <summary>All that decides in these rules, for the test of <see cref="Version"/>.</summary>
    internal static IEnumerable<string> Lists => ClosedKindWords.Concat(StarterHomes.Lists)
        .Concat(StarterStreets.Lists).Concat(TradeKeys.Select(key => $"{key}=words"))
        .Concat(UsualWords.SelectMany(trade => trade.Value.Select(word => $"{trade.Key}:{word}")))
        .Append($"{EditedSince:O}");

    public static StarterVerdict Judge(MapPlace place, StarterCatalog catalog)
    {
        if (place.EditedAt < EditedSince) return StarterVerdict.LeftOut(StarterRules.TooOld);
        if (StarterKinds.IsBarred(place.Tags) || SaysAClosedTrade(place.Tags))
            return StarterVerdict.LeftOut(StarterRules.BarredKind);
        var kinds = StarterKinds.Of(place.Tags).ToList();
        if (kinds.Count == 0) return StarterVerdict.LeftOut(StarterRules.NotAnAllowedKind);
        if (catalog.OpenCategoryOf(kinds[0]) is not { } categoryId)
            return StarterVerdict.LeftOut(StarterRules.ClosedCategory);
        if (kinds.Any(kind => kind.MayBeAHome) || StarterHomes.IsDrawnAsOne(place.Tags))
            return StarterVerdict.LeftOut(StarterRules.MaybeAHome);
        if (StarterNames.Of(place.Tags) is not { } names) return StarterVerdict.LeftOut(StarterRules.UnusableName);
        if (names.All.Any(StarterHomes.IsNamedAsOne)) return StarterVerdict.LeftOut(StarterRules.MaybeAHome);
        if (names.All.Any(name => BarredWords.IsIn(name, ClosedWordsFor(kinds))))
            return StarterVerdict.LeftOut(StarterRules.BarredWord);
        return StarterVerdict.Taken(new StarterListing(names.Shown, names.ShownKn, StarterStreets.Of(place.Tags),
            categoryId, place.Lat, place.Lon, names.Keys));
    }

    private static bool SaysAClosedTrade(IReadOnlyDictionary<string, string> tags) => TradeKeys.Any(key =>
        tags.TryGetValue(key, out var trades) && BarredWords.IsIn(trades, ClosedKindWords));

    private static HashSet<string> ClosedWordsFor(IEnumerable<StarterKind> kinds) =>
        kinds.Select(kind => ClosedWordsOfTrade.GetValueOrDefault(kind.CategorySlug)).OfType<HashSet<string>>()
            .FirstOrDefault(ClosedKindWords);
}
