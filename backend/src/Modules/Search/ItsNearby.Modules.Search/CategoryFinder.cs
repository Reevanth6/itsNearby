namespace ItsNearby.Modules.Search;

/// <summary>A category a run of query words matched, how strongly, and the locale of the term it matched.</summary>
internal sealed record CategoryCandidate(
    InterpretedCategory Category, TokenSpan Words, TermMatchStrength Strength, string Locale);

/// <summary>
/// 01 §3.2 step 6, SRCH-02.1, SRCH-03.3: the categories the query's words name, through category names and aliases in
/// English, Kannada and Kannada typed in Latin letters ("ನಲ್ಲಿ ರಿಪೇರಿ", "nalli repair", "tap repair"), and through
/// the keywords' other forms ("toothbrush" for "tooth brush").
/// </summary>
internal static class CategoryFinder
{
    /// <summary>Each category once, at its best match: most confident first, then the longest, then by id.</summary>
    public static IReadOnlyList<CategoryCandidate> Find(QueryScan scan, IReadOnlyList<KeywordPhrase> phrases)
    {
        var candidates = scan.FreeSpans()
            .SelectMany(span => MatchesAt(scan, span))
            .Concat(phrases.SelectMany(phrase => MatchesOfAlternatives(scan, phrase)))
            .ToList();
        return candidates.Where(candidate => !IsInsideStrongerPhrase(candidate, candidates))
            .OrderByDescending(candidate => candidate.Category.Confidence)
            .ThenByDescending(candidate => candidate.Words.Length)
            .ThenBy(candidate => candidate.Category.Id)
            .DistinctBy(candidate => candidate.Category.Id)
            .ToList();
    }

    private static IEnumerable<CategoryCandidate> MatchesAt(QueryScan scan, TokenSpan span)
    {
        var text = scan.TextOf(span);
        return scan.Vocabulary.Categories.Match(text, scan.Options.MinSimilarity, QueryScan.MinSimilarKeyLength)
            .Select(match => CandidateOf(match, text, span, scan.Options.MatchScore(match.Strength, match.Similarity)));
    }

    /// <summary>An equivalent form matches as a spelling variant would: it is not what was typed.</summary>
    private static IEnumerable<CategoryCandidate> MatchesOfAlternatives(QueryScan scan, KeywordPhrase phrase) =>
        phrase.Keyword.Alternatives
            .SelectMany(alternative => scan.Vocabulary.Categories.MatchExactOrSound(alternative))
            .Select(match => CandidateOf(match with { Strength = TermMatchStrength.Sound }, phrase.Keyword.Text,
                phrase.Words, scan.Options.SoundMatchScore));

    private static CategoryCandidate CandidateOf(
        TermMatch<CategoryTerm> match, string matchedText, TokenSpan words, double confidence)
    {
        var category = match.Payload.Category;
        var interpreted = new InterpretedCategory(category.Id, category.Kind, matchedText, Math.Round(confidence, 2));
        return new CategoryCandidate(interpreted, words, match.Strength, match.Payload.Locale);
    }

    /// <summary>
    /// "repair" alone is not a guess at another category when "tap repair" matched a name exactly or by sound.
    /// </summary>
    private static bool IsInsideStrongerPhrase(
        CategoryCandidate candidate, IReadOnlyList<CategoryCandidate> candidates) =>
        candidates.Any(other => other.Words.Length > candidate.Words.Length && candidate.Words.IsInside(other.Words)
            && other.Strength >= TermMatchStrength.Sound);
}
