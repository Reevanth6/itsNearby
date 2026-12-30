namespace ItsNearby.Modules.Search;

/// <summary>What a query asks for (01 §3.2 step 8), rule-based in V1.</summary>
public enum QueryIntent
{
    /// <summary>A product: a product category, a brand, a model number or a measure ("crompton 1200mm fan").</summary>
    Product,

    /// <summary>A service: only service categories ("plumber", "ನಲ್ಲಿ ರಿಪೇರಿ").</summary>
    Service,

    /// <summary>A provider's name. Only retrieval can tell (ST-032); the interpreter never returns it.</summary>
    ProviderName,

    /// <summary>A category with no query text (ST-032's <c>categoryId</c>); the interpreter never returns it.</summary>
    CategoryBrowse,

    /// <summary>Both, or nothing to go on.</summary>
    Mixed
}

/// <summary>One keyword of the query and the other forms that mean the same (joined/split, synonyms, script).</summary>
public sealed record QueryKeyword(string Text, IReadOnlyList<string> Alternatives);

/// <summary>A category the query names, the words that named it and how sure the match is (SRCH-03.3).</summary>
public sealed record InterpretedCategory(Guid Id, string Kind, string MatchedText, double Confidence);

/// <summary>
/// A brand the query names through a BRAND synonym, the words that named it and how sure the match is.
/// </summary>
public sealed record InterpretedBrand(string Name, string MatchedText, double Confidence);

/// <summary>
/// A locality the query names (SRCH-03.1), its centroid, the words that named it and how sure the match is. Applied
/// as the search origin only at or above <see cref="SearchQueryOptions.MinConfidence"/>.
/// </summary>
public sealed record InterpretedLocation(
    Guid LocalityId, string NameEn, string? NameKn, double Lat, double Lon, string MatchedText, double Confidence);

/// <summary>DEC-026 item 4: how the visitor's choice changed the place the words name.</summary>
public enum PlaceChoiceEffect
{
    /// <summary>An applied place was kept from being the origin; its words still left the keywords.</summary>
    TurnedOff,

    /// <summary>The place only offered was applied.</summary>
    OfferTaken
}

/// <summary>
/// What a second look searched for: the whole <paramref name="Text"/>, its place included, and the words to
/// <paramref name="Shown">show</paramref>, without it.
/// </summary>
public sealed record SearchedWords(string Text, string Shown);

/// <summary>
/// The understanding of one query (01 §3.2 steps 1–6 and 8, 07 SR-1, SRCH-02/03), for retrieval and the response's
/// <c>query</c> block (ST-032). <see cref="Normalized"/> is the query without the place and the
/// filler phrases ("tap repair near Whitefield" is "tap repair"). Confidences are not rounded: the thresholds compare
/// the exact score (0.6955 is below 0.7), and only the response rounds them (ST-032).
/// </summary>
public sealed record QueryInterpretation
{
    public required string Raw { get; init; }

    public required string Normalized { get; init; }

    /// <summary>
    /// en, kn, kn-Latn (Kannada in Latin letters) or mixed; null when the query has no Kannada or Latin letters.
    /// </summary>
    public string? DetectedLocale { get; init; }

    public required IReadOnlyList<QueryKeyword> Keywords { get; init; }

    /// <summary>
    /// A shop word stands in the query (DEC-110): shops are asked for, not things. Often it is no keyword then
    /// (<see cref="ShopWordFinder"/>); <see cref="Normalized"/> has it.
    /// </summary>
    public bool AsksForShop { get; init; }

    /// <summary>
    /// The queries to search for, one after the other, when this one finds nothing (<see cref="SecondLookWords"/>,
    /// DEC-110): each the whole text, its place included. Empty when there is nothing to change.
    /// </summary>
    public IReadOnlyList<string> SecondLookTexts { get; init; } = [];

    /// <summary>What to ask the listings when those find nothing either (BUG-084); null for nothing.</summary>
    public ListedWordsQuestion? ListedWordsQuestion { get; init; }

    /// <summary>
    /// Set when this is a second look (DEC-110): these words were searched for instead of the typed ones, which are in
    /// <see cref="Raw"/> and <see cref="Normalized"/>.
    /// </summary>
    public SearchedWords? SearchedFor { get; init; }

    /// <summary>Categories matched at or above the confidence threshold, the best first.</summary>
    public required IReadOnlyList<InterpretedCategory> Categories { get; init; }

    /// <summary>
    /// The best category match below the threshold: offered as "Did you mean …?", never applied (SRCH-03.2).
    /// </summary>
    public InterpretedCategory? CategorySuggestion { get; init; }

    /// <summary>
    /// The query asks to rent something a category rents out (ST-113): <see cref="Categories"/> are the ones that do,
    /// only their documents are searched, and the rental words aren't keywords.
    /// </summary>
    public RentalQuery? Rental { get; init; }

    /// <summary>The place in the query, applied as the origin (SRCH-03.1).</summary>
    public InterpretedLocation? Location { get; init; }

    /// <summary>
    /// A place the query may name, below the threshold: "Did you mean Whitefield?", and the search keeps the user's
    /// origin and the literal words (SRCH-03.1, SRCH-03.2).
    /// </summary>
    public InterpretedLocation? LocationSuggestion { get; init; }

    /// <summary>
    /// What the visitor's choice about the place changed (DEC-026 item 4); null when it changed nothing, as for no
    /// choice, OFF on a place only offered, or an id other than the one offered.
    /// </summary>
    public PlaceChoiceEffect? PlaceChoice { get; init; }

    /// <summary>A brand the query names through a BRAND synonym (the catalog's brands come with ST-060).</summary>
    public InterpretedBrand? Brand { get; init; }

    /// <summary>
    /// 07 SR-4: the <c>brand|model|</c> starts of the identity keys of the offers the query names exactly (ST-060
    /// design §23.14 item 4); empty without a brand or a model number. For retrieval and the interpretation sample, not
    /// the response.
    /// </summary>
    public IReadOnlyList<string> ModelKeys { get; init; } = [];

    public required QueryIntent Intent { get; init; }

    public required double IntentConfidence { get; init; }

    /// <summary>A place or category was suggested instead of applied (the response's <c>uncertain</c>).</summary>
    public bool IsUncertain => LocationSuggestion is not null || CategorySuggestion is not null;
}

/// <summary>Query understanding settings (API appsettings.json "Search:Query"; provisional defaults, A-09).</summary>
public sealed class SearchQueryOptions
{
    public const string Section = "Search:Query";

    /// <summary>
    /// A-09: a place or category below this confidence is not applied silently but offered as "Did you mean …?"
    /// (SRCH-03.2; 01, 03 and 07 say 0.7; 02 §SRCH-03.2 says 0.6, to align under ST-086).
    /// </summary>
    public double MinConfidence { get; set; } = 0.7;

    /// <summary>Below this a weak match is neither applied nor offered.</summary>
    public double MinSuggestionConfidence { get; set; } = 0.4;

    /// <summary>
    /// The trigram similarity (0–1] of two sound keys from which a misspelt word still matches a term
    /// ("whitfield" for Whitefield).
    /// </summary>
    public double MinSimilarity { get; set; } = 0.5;

    // A match's confidence: 1 for the exact text, SoundMatchScore for a spelling variant or the other script, the
    // key similarity times SimilarMatchScale for a misspelling. A place's is then lowered by the factors below.
    // search-relevance tunes them against the relevance corpus (ST-034).

    public double SoundMatchScore { get; set; } = 0.9;

    public double SimilarMatchScale { get; set; } = 0.85;

    /// <summary>A place with no marker around it ("near", "in", "alli", "hatra"): "plumber whitefield".</summary>
    public double UnmarkedPlaceFactor { get; set; } = 0.8;

    /// <summary>A place whose words also name a category: more likely what is searched for than where.</summary>
    public double PlaceAlsoCategoryFactor { get; set; } = 0.5;

    /// <summary>A name several localities share (two villages called Kannalli).</summary>
    public double AmbiguousPlaceFactor { get; set; } = 0.9;

    /// <summary>The most model numbers worth a key are taken from a query.</summary>
    public const int ModelKeysCeiling = 10;

    /// <summary>
    /// 07 SR-4, ST-060 design §23.14 item 4: the most brand and model keys a query's exact-model path looks up.
    /// </summary>
    public int MaxModelKeys { get; set; } = 3;

    /// <summary>The most <see cref="MaxWords"/> may be: 200 characters can hold 100 words.</summary>
    public const int WordsCeiling = 50;

    /// <summary>
    /// DEC-097: only a query's first words are read. Each costs about 2 ms of processor time to understand, which no
    /// time limit ends, and then a condition on the documents.
    /// </summary>
    public int MaxWords { get; set; } = 20;

    /// <summary>The confidence of a match before any place factor.</summary>
    public double MatchScore(TermMatchStrength strength, double similarity) => strength switch
    {
        TermMatchStrength.Exact => 1,
        TermMatchStrength.Sound => SoundMatchScore,
        _ => similarity * SimilarMatchScale
    };

    /// <summary>Fails at API start, not on the first search.</summary>
    public void EnsureValid()
    {
        foreach (var (name, value) in Fractions())
        {
            if (value is <= 0 or > 1)
                throw new InvalidOperationException($"{Section}:{name} must be above 0 and at most 1.");
        }
        if (MaxModelKeys is < 1 or > ModelKeysCeiling)
            throw new InvalidOperationException(
                $"{Section}:{nameof(MaxModelKeys)} must be from 1 to {ModelKeysCeiling}.");
        if (MaxWords is < 1 or > WordsCeiling)
            throw new InvalidOperationException($"{Section}:{nameof(MaxWords)} must be from 1 to {WordsCeiling}.");
        if (MinSuggestionConfidence > MinConfidence)
            throw new InvalidOperationException(
                $"{Section}:{nameof(MinSuggestionConfidence)} must be at most {nameof(MinConfidence)}.");
    }

    private (string Name, double Value)[] Fractions() =>
    [
        (nameof(MinConfidence), MinConfidence), (nameof(MinSuggestionConfidence), MinSuggestionConfidence),
        (nameof(MinSimilarity), MinSimilarity), (nameof(SoundMatchScore), SoundMatchScore),
        (nameof(SimilarMatchScale), SimilarMatchScale), (nameof(UnmarkedPlaceFactor), UnmarkedPlaceFactor),
        (nameof(PlaceAlsoCategoryFactor), PlaceAlsoCategoryFactor), (nameof(AmbiguousPlaceFactor), AmbiguousPlaceFactor)
    ];
}
