using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>A keyword, the words it spans and the brand it names (a BRAND synonym).</summary>
internal sealed record KeywordPhrase(TokenSpan Words, QueryKeyword Keyword, InterpretedBrand? Brand);

/// <summary>
/// 01 §3.2 steps 4, 5b and 6: the words left after the place and the filler phrases, in query order, each with the
/// other forms that mean the same. A phrase a synonym names ("tooth brush") stays one keyword with its joined form;
/// a Kannada word also carries its Latin spelling ("ನಲ್ಲಿ" is also "nalli"), so both forms are searched.
/// </summary>
internal static class KeywordFinder
{
    public static IReadOnlyList<KeywordPhrase> Find(QueryScan scan)
    {
        var phrases = new List<KeywordPhrase>();
        for (var start = 0; start < scan.Tokens.Count; start++)
        {
            if (scan.IsTaken(start)) continue;
            var phrase = PhraseAt(scan, start);
            phrases.Add(phrase);
            start = phrase.Words.End - 1;
        }
        return phrases;
    }

    /// <summary>The longest free words from <paramref name="start"/> a synonym names, else that one word.</summary>
    private static KeywordPhrase PhraseAt(QueryScan scan, int start)
    {
        var synonymSpan = scan.LongestFreeSpanAt(start, span => SynonymsOf(scan, span).Count > 0);
        var span = synonymSpan ?? new TokenSpan(start, 1);
        var text = scan.TextOf(span);
        var synonyms = synonymSpan is null ? [] : SynonymsOf(scan, span);
        var alternatives = synonyms.SelectMany(synonym => synonym.Payload.ExpandsTo)
            .Select(QueryText.Normalize)
            .Append(LatinFormOf(scan, span, text))
            .Where(alternative => alternative.Length > 0 && alternative != text)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        foreach (var synonym in synonyms) scan.NoteMatchedLocale(synonym.Payload.Locale);
        return new KeywordPhrase(span, new QueryKeyword(text, alternatives), BrandOf(scan, synonyms, text));
    }

    /// <summary>Exact matches come first, so an exact brand wins over a spelling variant of another.</summary>
    private static IReadOnlyList<TermMatch<VocabularySynonym>> SynonymsOf(QueryScan scan, TokenSpan span) =>
        scan.Vocabulary.Expansions.MatchExactOrSound(scan.TextOf(span));

    /// <summary>A BRAND synonym names its brand: what it expands to ("havels" is Havells), else its own term.</summary>
    private static InterpretedBrand? BrandOf(
        QueryScan scan, IReadOnlyList<TermMatch<VocabularySynonym>> synonyms, string matchedText) =>
        synonyms.Where(synonym => synonym.Payload.Kind == SynonymKinds.Brand)
            .Select(synonym => new InterpretedBrand(synonym.Payload.ExpandsTo.FirstOrDefault() ?? synonym.Payload.Term,
                matchedText, scan.Options.MatchScore(synonym.Strength, synonym.Similarity)))
            .FirstOrDefault();

    private static string LatinFormOf(QueryScan scan, TokenSpan span, string text)
    {
        var hasKannada = Enumerable.Range(span.Start, span.Length)
            .Any(index => scan.Tokens[index].Script is TokenScript.Kannada or TokenScript.Mixed);
        return hasKannada ? KannadaTransliterator.ToLatin(text) : text;
    }
}
