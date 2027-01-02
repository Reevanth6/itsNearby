using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Query understanding (ST-031; 01 §3.2 steps 2–6 and 8; SRCH-02, SRCH-03), in process and in memory (ARC-01.4): every
/// query is interpreted against the taxonomy's vocabulary prepared by <see cref="QueryVocabularyCache"/>, so no
/// interpretation cache is needed (07 SR-1). Steps 1 (input validation) and 9 onwards are retrieval's (ST-032).
/// Step 7, for a query that finds nothing, is <see cref="SecondLookWords"/>' (DEC-110).
/// </summary>
public sealed class QueryInterpreter(QueryVocabularyCache vocabularies, SearchQueryOptions options)
{
    public async Task<QueryInterpretation> InterpretAsync(string raw, CancellationToken ct)
    {
        var vocabulary = await vocabularies.GetAsync(ct);
        return Interpret(raw, vocabulary, options);
    }

    /// <summary>
    /// The interpretation of one query against a prepared vocabulary, with the visitor's choice about its place
    /// (DEC-026 item 4). A pure function.
    /// </summary>
    public static QueryInterpretation Interpret(string raw, QueryVocabulary vocabulary, SearchQueryOptions options,
        QueryPlaceChoice? placeChoice = null) =>
        Read(raw, QueryScan.Of(QueryText.Normalize(raw), vocabulary, options), placeChoice, isSecondLook: false);

    /// <summary>
    /// One of a query's <see cref="QueryInterpretation.SecondLookTexts"/>, read as any query is, but a shop word always
    /// leaves the keywords, and it has no second look of its own (DEC-110).
    /// </summary>
    public static QueryInterpretation InterpretAgain(string secondLookText, QueryVocabulary vocabulary,
        SearchQueryOptions options, QueryPlaceChoice? placeChoice = null) =>
        Read(secondLookText, QueryScan.Of(QueryText.Normalize(secondLookText), vocabulary, options), placeChoice,
            isSecondLook: true);

    private static QueryInterpretation Read(string raw, QueryScan scan, QueryPlaceChoice? placeChoice,
        bool isSecondLook)
    {
        var place = TakePlace(scan, placeChoice);
        var asksForShop = ShopWordFinder.AsksForShop(scan);
        RemoveFillerPhrases(scan);
        var phrases = KeywordFinder.Find(scan);
        var rental = RentalFinder.Find(scan);
        // Neither a part of a name nor words to correct or leave out.
        IReadOnlyList<TokenSpan> settledWords = [.. place.OfferedWords, .. rental.Words];
        // Rental words are shown but removed from the keywords below. Because they are settled, they never change
        // whether a shop word counts as part of a name.
        var typedPhrases = phrases;
        if (rental.Rental is not null)
        {
            // "bike on rent" searches for "bike", among who rents them out (ST-113 design §3).
            foreach (var words in rental.Words) scan.Take(words);
            phrases = KeywordFinder.Find(scan);
        }
        var (categories, categorySuggestion) = ChooseCategories(scan, phrases, rental);
        var brand = phrases.Select(phrase => phrase.Brand).FirstOrDefault(phraseBrand => phraseBrand is not null);
        var (intent, intentConfidence) = IntentRules.Of(categories, brand, phrases, scan);
        var shopWords = ShopWordFinder.Read(scan, phrases, settledWords, isSecondLook);
        var typed = new SecondLookWords.TypedWords(scan, phrases, settledWords, NamesCategory: categories.Count > 0);
        return new QueryInterpretation
        {
            Raw = raw,
            Normalized = NormalizedOf(scan, typedPhrases, isSecondLook && shopWords.IsPartOfName),
            DetectedLocale = LocaleOf(scan),
            Keywords = shopWords.Keywords.Select(phrase => phrase.Keyword).ToList(),
            AsksForShop = asksForShop,
            // Worked out for every query, though few need them: the scan isn't kept, and the cost doesn't show in a
            // search's time (perf/history/search, 2026-12-29: p95 91.3 ms with it, 91.0 and 93.5 without).
            SecondLookTexts = isSecondLook
                ? []
                : SecondLookWords.TextsOf(typed, shopWords.IsPartOfName),
            ListedWordsQuestion = isSecondLook ? null : SecondLookWords.QuestionOf(typed),
            Categories = categories,
            CategorySuggestion = categorySuggestion,
            Rental = rental.Rental,
            Location = place.Applied,
            LocationSuggestion = place.Offered,
            PlaceChoice = place.ChoiceEffect,
            Brand = brand,
            ModelKeys = ModelFinder.KeysOf(scan, phrases, place.OfferedWords),
            Intent = intent,
            IntentConfidence = intentConfidence
        };
    }

    /// <summary>
    /// The query without its place and fillers. A second look says which words it searched for, so a shop word it left
    /// out of a name isn't among them.
    /// </summary>
    private static string NormalizedOf(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases, bool isNameCut)
    {
        var shown = isNameCut ? ShopWordFinder.WithoutShopWords(scan, phrases) : phrases;
        return string.Join(' ', shown.Select(phrase => phrase.Keyword.Text));
    }

    /// <summary>
    /// The place <see cref="Interpret"/> would search from, or null: its first step alone, for the suggestions, which
    /// ask at every keystroke (their speed: perf/history/suggestions). A step put before the place in
    /// <see cref="Interpret"/> belongs here too; QueryReaderTests compares the two.
    /// </summary>
    public static InterpretedLocation? PlaceIn(string raw, QueryVocabulary vocabulary, SearchQueryOptions options) =>
        TakePlace(QueryScan.Of(QueryText.Normalize(raw), vocabulary, options), choice: null).Applied;

    /// <summary>
    /// SRCH-03.1: a place at or above the threshold becomes the origin and its words, markers included, leave the
    /// keywords. Below it but above the suggestion threshold it is only offered ("Did you mean Whitefield?") and its
    /// words stay keywords, so nothing the user typed is lost (SRCH-03.2). The visitor may take the offered place,
    /// which is then applied as a confident one; or turn an applied place off, whose words still leave the keywords,
    /// so the rest of the text is searched from the origin sent (DEC-026 item 4). Taken here, before categories are
    /// matched, as a place's word may also name a category.
    /// </summary>
    private static TakenPlace TakePlace(QueryScan scan, QueryPlaceChoice? choice)
    {
        var place = PlaceFinder.FindBest(scan);
        if (place is null || place.Location.Confidence < scan.Options.MinSuggestionConfidence) return TakenPlace.None;
        scan.NoteMatchedLocale(place.Locale);
        var isConfident = place.Location.Confidence >= scan.Options.MinConfidence;
        var isOfferTaken = !isConfident && choice?.OfferedLocalityId == place.Location.LocalityId;
        if (!isConfident && !isOfferTaken)
            return new TakenPlace(null, place.Location, null) { OfferedWords = place.Words };
        foreach (var words in place.Words) scan.Take(words);
        if (isOfferTaken) return new TakenPlace(place.Location, null, PlaceChoiceEffect.OfferTaken);
        return choice is { IsOff: true }
            ? new TakenPlace(null, null, PlaceChoiceEffect.TurnedOff)
            : new TakenPlace(place.Location, null, null);
    }

    /// <summary>The place applied or offered, and what the visitor's choice changed (null: nothing).</summary>
    private sealed record TakenPlace(
        InterpretedLocation? Applied, InterpretedLocation? Offered, PlaceChoiceEffect? ChoiceEffect)
    {
        public static readonly TakenPlace None = new(null, null, null);

        /// <summary>The words of a place only offered: they stay keywords, but are never a model number.</summary>
        public IReadOnlyList<TokenSpan> OfferedWords { get; init; } = [];
    }

    /// <summary>
    /// 01 §3.2 step 5a: phrases meaning "close to me" with no place ("near by", "ಹತ್ತಿರ", "hatra") are removed, longest
    /// first, and never become keywords or a place: the search keeps the current origin (LOC-01.9).
    /// </summary>
    private static void RemoveFillerPhrases(QueryScan scan)
    {
        foreach (var span in scan.FreeSpans())
        {
            var fillers = scan.Vocabulary.Fillers.MatchExactOrSound(scan.TextOf(span));
            if (fillers.Count == 0) continue;
            scan.Take(span);
            foreach (var filler in fillers) scan.NoteMatchedLocale(filler.Payload.Locale);
        }
    }

    /// <summary>
    /// SRCH-03.2, SRCH-03.3: categories at or above the threshold are applied, the best first. When none is, the best
    /// one above the suggestion threshold is offered as "Did you mean …?" and never applied. A rented item's categories
    /// are the only ones (ST-113); and with a rental word nothing else is guessed at, as "house on rent" resembles
    /// "housekeeping".
    /// </summary>
    private static (IReadOnlyList<InterpretedCategory> Applied, InterpretedCategory? Suggested) ChooseCategories(
        QueryScan scan, IReadOnlyList<KeywordPhrase> phrases, RentalReading rental)
    {
        var candidates = rental.Rental is null ? CategoryFinder.Find(scan, phrases) : rental.Categories;
        var applied = candidates.Where(candidate => candidate.Category.Confidence >= scan.Options.MinConfidence)
            .ToList();
        var suggestion = applied.Count > 0
            ? null
            : rental.Words.Count > 0
                ? rental.Suggestion
                : candidates.FirstOrDefault(candidate =>
                    candidate.Category.Confidence >= scan.Options.MinSuggestionConfidence);
        foreach (var candidate in applied.Append(suggestion).OfType<CategoryCandidate>())
            scan.NoteMatchedLocale(candidate.Locale);
        return (applied.Select(candidate => candidate.Category).ToList(), suggestion?.Category);
    }

    /// <summary>
    /// Both scripts: mixed. Kannada letters only: kn. Latin letters only: kn-Latn when a word matched Kannada or a
    /// Kannada-in-Latin term ("nalli repair", "Whitefield alli"), else en. Neither (digits, another script): null.
    /// </summary>
    private static string? LocaleOf(QueryScan scan)
    {
        var hasKannada = scan.Tokens.Any(token => token.Script is TokenScript.Kannada or TokenScript.Mixed);
        var hasLatin = scan.Tokens.Any(token => token.Script is TokenScript.Latin or TokenScript.Alphanumeric
            or TokenScript.Mixed);
        if (hasKannada) return hasLatin ? QueryVocabulary.MixedScripts : QueryVocabulary.Kannada;
        if (!hasLatin) return null;
        var isKannadaInLatin = scan.MatchedLocales.Contains(QueryVocabulary.Kannada)
            || scan.MatchedLocales.Contains(QueryVocabulary.KannadaInLatin);
        return isKannadaInLatin ? QueryVocabulary.KannadaInLatin : QueryVocabulary.English;
    }
}

/// <summary>
/// 01 §3.2 step 8, rule-based in V1. The confidences describe the rule that decided; nothing is applied or filtered
/// by them yet, so they stay out of config until search-relevance tunes intent against the corpus (ST-034).
/// </summary>
internal static class IntentRules
{
    private const double BrandConfidence = 0.9;
    private const double ModelOrMeasureConfidence = 0.8;
    private const double KeywordsOnlyConfidence = 0.3;

    /// <summary>
    /// The applied categories' kinds decide (all SERVICE: Service; all PRODUCT: Product; else Mixed), at the best
    /// category's confidence. Without a category, a brand or a model number or measure ("hs-1200", "1200mm") means
    /// Product ("Havells 1200mm fan", 01 §8 J01). Anything else is Mixed.
    /// </summary>
    public static (QueryIntent Intent, double Confidence) Of(IReadOnlyList<InterpretedCategory> categories,
        InterpretedBrand? brand, IReadOnlyList<KeywordPhrase> phrases, QueryScan scan)
    {
        if (categories.Count > 0) return (IntentOfKinds(categories), categories[0].Confidence);
        if (brand is not null) return (QueryIntent.Product, BrandConfidence);
        var hasModelOrMeasure = phrases.SelectMany(phrase => phrase.Words.Indexes())
            .Any(index => scan.Tokens[index].Script == TokenScript.Alphanumeric);
        if (hasModelOrMeasure) return (QueryIntent.Product, ModelOrMeasureConfidence);
        return (QueryIntent.Mixed, phrases.Count > 0 ? KeywordsOnlyConfidence : 0);
    }

    private static QueryIntent IntentOfKinds(IReadOnlyList<InterpretedCategory> categories) =>
        categories.Select(category => category.Kind).Distinct().ToList() switch
        {
            [CategoryKinds.Service] => QueryIntent.Service,
            [CategoryKinds.Product] => QueryIntent.Product,
            _ => QueryIntent.Mixed
        };
}
