using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>A small search vocabulary like the seed's (migrations 0004, 0006, 0015, 0016, 0018), for ST-031.</summary>
internal static class TestVocabulary
{
    /// <summary>
    /// Kannada names are seeded with it (ವೈಟ್ + ZWNJ + ಫೀಲ್ಡ್); queries are typed with or without it.
    /// </summary>
    private const char ZeroWidthNonJoiner = (char)0x200C;

    public static readonly Guid Plumbing = Guid.Parse("00000000-0000-0000-0000-000000000011");
    public static readonly Guid Fans = Guid.Parse("00000000-0000-0000-0000-000000000021");
    public static readonly Guid AcRepair = Guid.Parse("00000000-0000-0000-0000-000000000031");
    public static readonly Guid Toothbrushes = Guid.Parse("00000000-0000-0000-0000-000000000041");
    public static readonly Guid Sarees = Guid.Parse("00000000-0000-0000-0000-000000000051");
    public static readonly Guid Pharmacy = Guid.Parse("00000000-0000-0000-0000-000000000061");

    public static readonly Guid Whitefield = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid HsrLayout = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    public static readonly Guid Koramangala = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    public static readonly Guid Chickpet = Guid.Parse("00000000-0000-0000-0000-0000000000a4");
    public static readonly Guid KannalliNorth = Guid.Parse("00000000-0000-0000-0000-0000000000a5");
    public static readonly Guid KannalliSouth = Guid.Parse("00000000-0000-0000-0000-0000000000a6");
    public static readonly Guid IndiranagarVillage = Guid.Parse("00000000-0000-0000-0000-0000000000a7");
    public static readonly Guid Indiranagar = Guid.Parse("00000000-0000-0000-0000-0000000000a8");
    // The broader Hebbal and the hamlet: the broader one has the larger id, so only its kind puts it first.
    public static readonly Guid Hebbal = Guid.Parse("00000000-0000-0000-0000-0000000000aa");
    public static readonly Guid HebbalKempapura = Guid.Parse("00000000-0000-0000-0000-0000000000a9");
    // Two places sharing an alias, equally broad: the English name decides, not the id.
    public static readonly Guid Krishnarajapuram = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    public static readonly Guid KrPuramColony = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    /// <summary>Windows for these tests alone: price 30 days, stock 72 hours, service details 90 days.</summary>
    public static readonly CategoryFreshness DefaultFreshness =
        new(TimeSpan.FromDays(30), TimeSpan.FromHours(72), TimeSpan.FromDays(90));

    public static SearchVocabulary Source { get; } = new(Categories(), Localities(), Synonyms(), DefaultFreshness);

    public static QueryVocabulary Prepared { get; } = new(Source);

    public static QueryInterpretation Interpret(string raw, SearchQueryOptions? options = null) =>
        QueryInterpreter.Interpret(raw, Prepared, options ?? new SearchQueryOptions());

    public static Guid[] CategoryIds(QueryInterpretation interpretation) =>
        [.. interpretation.Categories.Select(category => category.Id)];

    private static List<VocabularyCategory> Categories() =>
    [
        new(Plumbing, CategoryKinds.Service, "Plumbing", "ಕೊಳಾಯಿ",
        [
            new("kn", "ನಲ್ಲಿ ರಿಪೇರಿ"), new("kn-Latn", "nalli repair"), new("en", "tap repair"),
            new("en", "plumber")
        ], null, DefaultFreshness),
        new(Fans, CategoryKinds.Product, "Fans", $"ಫ್ಯಾನ್{ZeroWidthNonJoiner}ಗಳು", [new("en", "ceiling fan")], null,
            DefaultFreshness),
        new(AcRepair, CategoryKinds.Service, "AC repair", "ಎಸಿ ದುರಸ್ತಿ", [], null, DefaultFreshness),
        new(Toothbrushes, CategoryKinds.Product, "Toothbrushes", null, [], null, DefaultFreshness),
        new(Sarees, CategoryKinds.Product, "Sarees", "ಸೀರೆಗಳು", [new("en", "chickpet sarees"), new("en", "chickpet")],
            null, DefaultFreshness),
        new(Pharmacy, CategoryKinds.Mixed, "Pharmacy", "ಔಷಧಾಲಯ", [new("en", "medical shop")], null, DefaultFreshness)
    ];

    private static List<VocabularyLocality> Localities() =>
    [
        new(Whitefield, "Whitefield", $"ವೈಟ್{ZeroWidthNonJoiner}ಫೀಲ್ಡ್", ["whitefield", "vaitfild"],
            12.9698, 77.75, true, 0),
        new(HsrLayout, "HSR Layout", $"ಎಚ್{ZeroWidthNonJoiner}ಎಸ್{ZeroWidthNonJoiner}ಆರ್ ಲೇಔಟ್", ["hsr"],
            12.9116, 77.6474, true, 0),
        new(Koramangala, "Koramangala", "ಕೋರಮಂಗಲ", [], 12.9352, 77.6245, true, 0),
        new(Chickpet, "Chickpet", "ಚಿಕ್ಕಪೇಟೆ", [], 12.9700, 77.5780, false, 0),
        new(KannalliSouth, "Kannalli", null, [], 12.9500, 77.4500, false, 5),
        new(KannalliNorth, "Kannalli", null, [], 13.0500, 77.4600, false, 5),
        new(IndiranagarVillage, "Indiranagar", null, [], 13.1, 77.7, false, 5),
        new(Indiranagar, "Indiranagar", "ಇಂದಿರಾನಗರ", [], 12.9784, 77.6408, true, 0),
        new(HebbalKempapura, "Hebbal", null, [], 13.04, 77.59, false, 3),
        new(Hebbal, "Hebbal", "ಹೆಬ್ಬಾಳ", [], 13.0358, 77.597, false, 0),
        new(Krishnarajapuram, "Krishnarajapuram", null, ["kr puram"], 13.0, 77.69, false, 4),
        new(KrPuramColony, "KR Puram Colony", null, ["kr puram"], 13.01, 77.7, false, 4)
    ];

    private static List<VocabularySynonym> Synonyms() =>
    [
        new("en", "near by", [], SynonymKinds.Filler),
        new("en", "nearby", [], SynonymKinds.Filler),
        new("en", "near me", [], SynonymKinds.Filler),
        new("kn", "ಹತ್ತಿರ", [], SynonymKinds.Filler),
        new("kn-Latn", "hatra", [], SynonymKinds.Filler),
        new("kn-Latn", "hattira", [], SynonymKinds.Filler),
        new("kn-Latn", "pakka", [], SynonymKinds.Filler),
        new("en", "rent", [], SynonymKinds.Rental),
        new("en", "shop", [], SynonymKinds.Shop),
        new("en", "store", [], SynonymKinds.Shop),
        new("kn-Latn", "angadi", [], SynonymKinds.Filler),
        new("kn-Latn", "angadi", [], SynonymKinds.Shop),
        new("en", "tooth brush", ["toothbrush"], SynonymKinds.Compound),
        new("en", "toothbrush", ["tooth brush"], SynonymKinds.Compound),
        new("en", "silk saree", ["silksaree"], SynonymKinds.Compound),
        new("en", "havels", ["Havells"], SynonymKinds.Brand),
        new("en", "crompton", [], SynonymKinds.Brand),
        new("kn-Latn", "seere", ["saree"], SynonymKinds.Transliteration)
    ];
}
