using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Query understanding (ST-031; 01 §3.2 steps 2–6 and 8; SRCH-02, SRCH-03), in process and in memory (ARC-01.4): the
/// taxonomy's vocabulary is prepared once per taxonomy snapshot and every query is interpreted against it, so no
/// interpretation cache is needed (07 SR-1). Steps 1 (input validation) and 9 onwards are retrieval's (ST-032);
/// step 7 (spelling suggestions when results are few) is ST-033's.
/// </summary>
/// <remarks>
/// One per API process. The prepared vocabulary is immutable and replaced by one reference swap when the taxonomy
/// reloads, so queries never lock and only one vocabulary is held. Queries that see a reload at the same moment may
/// each prepare it, and one still holding the old snapshot may put the old one back: wasted work around a reload,
/// never a wrong answer, as each query uses the vocabulary of the snapshot it was given.
/// </remarks>
public sealed class QueryInterpreter(ISearchVocabularySource vocabularySource, SearchQueryOptions options)
{
    private QueryVocabulary? preparedVocabulary;

    public async Task<QueryInterpretation> InterpretAsync(string raw, CancellationToken ct)
    {
        var vocabulary = await PreparedVocabularyAsync(ct);
        return Interpret(raw, vocabulary, options);
    }

    /// <summary>The interpretation of one query against a prepared vocabulary. A pure function.</summary>
    public static QueryInterpretation Interpret(string raw, QueryVocabulary vocabulary, SearchQueryOptions options)
    {
        var scan = new QueryScan(QueryText.Tokenize(QueryText.Normalize(raw)), vocabulary, options);
        var (location, locationSuggestion) = TakePlace(scan);
        RemoveFillerPhrases(scan);
        var phrases = KeywordFinder.Find(scan);
        var (categories, categorySuggestion) = ChooseCategories(scan, phrases);
        var brand = phrases.Select(phrase => phrase.Brand).FirstOrDefault(phraseBrand => phraseBrand is not null);
        var (intent, intentConfidence) = IntentRules.Of(categories, brand, phrases, scan);
        return new QueryInterpretation
        {
            Raw = raw,
            Normalized = string.Join(' ', phrases.Select(phrase => phrase.Keyword.Text)),
            DetectedLocale = LocaleOf(scan),
            Keywords = phrases.Select(phrase => phrase.Keyword).ToList(),
            Categories = categories,
            CategorySuggestion = categorySuggestion,
            Location = location,
            LocationSuggestion = locationSuggestion,
            Brand = brand,
            Intent = intent,
            IntentConfidence = intentConfidence
        };
    }

    private async Task<QueryVocabulary> PreparedVocabularyAsync(CancellationToken ct)
    {
        var source = await vocabularySource.GetAsync(ct);
        var prepared = Volatile.Read(ref preparedVocabulary);
        if (prepared is not null && ReferenceEquals(prepared.Source, source)) return prepared;
        prepared = new QueryVocabulary(source);
        Volatile.Write(ref preparedVocabulary, prepared);
        return prepared;
    }

    /// <summary>
    /// SRCH-03.1: a place at or above the threshold becomes the origin and its words, markers included, leave the
    /// keywords. Below it but above the suggestion threshold it is only offered ("Did you mean Whitefield?") and its
    /// words stay keywords, so nothing the user typed is lost (SRCH-03.2).
    /// </summary>
    private static (InterpretedLocation? Applied, InterpretedLocation? Suggested) TakePlace(QueryScan scan)
    {
        var place = PlaceFinder.FindBest(scan);
        if (place is null || place.Location.Confidence < scan.Options.MinSuggestionConfidence) return (null, null);
        scan.NoteMatchedLocale(place.Locale);
        if (place.Location.Confidence < scan.Options.MinConfidence) return (null, place.Location);
        foreach (var words in place.Words) scan.Take(words);
        return (place.Location, null);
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
    /// one above the suggestion threshold is offered as "Did you mean …?" and never applied.
    /// </summary>
    private static (IReadOnlyList<InterpretedCategory> Applied, InterpretedCategory? Suggested) ChooseCategories(
        QueryScan scan, IReadOnlyList<KeywordPhrase> phrases)
    {
        var candidates = CategoryFinder.Find(scan, phrases);
        var applied = candidates.Where(candidate => candidate.Category.Confidence >= scan.Options.MinConfidence)
            .ToList();
        var suggestion = applied.Count > 0
            ? null
            : candidates.FirstOrDefault(candidate =>
                candidate.Category.Confidence >= scan.Options.MinSuggestionConfidence);
        foreach (var candidate in applied.Append(suggestion).OfType<CategoryCandidate>())
            scan.NoteMatchedLocale(candidate.Locale);
        return (applied.Select(candidate => candidate.Category).ToList(), suggestion?.Category);
    }

    /// <summary>
    /// Both scripts: mixed. Kannada letters only: kn. Latin letters only: kn-Latn when a word matched Kannada or a
    /// Kannada-in-Latin term ("nalli repair", "Whitefield alli"), else en. No letters: null.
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
        var hasModelOrMeasure = phrases.SelectMany(phrase => Enumerable.Range(phrase.Words.Start, phrase.Words.Length))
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
