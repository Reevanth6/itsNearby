using System.Text;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>How well a category name or alias matches a search, strongest last (SCR-MC-12, DEC-010).</summary>
public enum MatchStrength
{
    None = 0,
    /// <summary>Spelt differently but close enough ("barathnatyam" for "bharatanatyam", 08 §1.4).</summary>
    Similar = 1,
    Contains = 2,
    WordPrefix = 3,
    Exact = 4
}

/// <summary>A match: the strength decides first, then the trigram similarity.</summary>
public readonly record struct TextMatchResult(MatchStrength Strength, double Similarity)
    : IComparable<TextMatchResult>
{
    public int CompareTo(TextMatchResult other) =>
        Strength != other.Strength ? Strength.CompareTo(other.Strength) : Similarity.CompareTo(other.Similarity);
}

/// <summary>A name or alias prepared once for matching: normalised text and its trigrams.</summary>
public sealed record SearchableText(string Normalized, IReadOnlySet<string> Trigrams)
{
    public static SearchableText Of(string text)
    {
        var normalized = TextMatch.Normalize(text);
        return new SearchableText(normalized, TextMatch.Trigrams(normalized));
    }
}

/// <summary>
/// Search within categories: names and aliases compared after the same normalisation, with pg_trgm-style trigram
/// similarity for misspellings. Pure functions, so the whole taxonomy can be searched in memory (ARC-01.4).
/// </summary>
public static class TextMatch
{
    /// <summary>
    /// NFKC, lower case, single spaces. Combining accents (U+0300–U+036F) are dropped ("décor" finds "decor") and
    /// zero-width (non-)joiners too: Kannada keyboards type them inconsistently (ಫ್ಯಾನ್‌ಗಳು). Kannada vowel signs are
    /// outside that range, so they are kept. Letters unaccent also folds (ß, æ, ø, ł) are left to search-relevance.
    /// </summary>
    public static string Normalize(string text)
    {
        var folded = new string(text.Normalize(NormalizationForm.FormKD).Where(character => !IsIgnored(character))
            .ToArray());
        return string.Join(' ', folded.Normalize(NormalizationForm.FormKC).ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>As pg_trgm: each word padded with two spaces before and one after, then every 3 characters.</summary>
    public static IReadOnlySet<string> Trigrams(string normalizedText)
    {
        var trigrams = new HashSet<string>(StringComparer.Ordinal);
        foreach (var word in Words(normalizedText))
        {
            var padded = "  " + word + " ";
            for (var start = 0; start + 3 <= padded.Length; start++)
            {
                trigrams.Add(padded.Substring(start, 3));
            }
        }
        return trigrams;
    }

    /// <summary>Shared trigrams over all distinct trigrams, from 0 to 1 (pg_trgm's similarity()).</summary>
    public static double Similarity(IReadOnlySet<string> first, IReadOnlySet<string> second)
    {
        if (first.Count == 0 || second.Count == 0) return 0;
        var shared = first.Count(second.Contains);
        return (double)shared / (first.Count + second.Count - shared);
    }

    /// <summary>How well <paramref name="text"/> matches <paramref name="query"/>; both already normalised.</summary>
    public static TextMatchResult Compare(SearchableText query, SearchableText text, double misspellingThreshold)
    {
        var similarity = Similarity(query.Trigrams, text.Trigrams);
        var strength = text.Normalized == query.Normalized ? MatchStrength.Exact
            : StartsAWord(text.Normalized, query.Normalized) ? MatchStrength.WordPrefix
            : text.Normalized.Contains(query.Normalized, StringComparison.Ordinal) ? MatchStrength.Contains
            : similarity >= misspellingThreshold ? MatchStrength.Similar
            : MatchStrength.None;
        return new TextMatchResult(strength, similarity);
    }

    private static bool StartsAWord(string text, string query) =>
        text.StartsWith(query, StringComparison.Ordinal) || text.Contains(" " + query, StringComparison.Ordinal);

    private static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        foreach (var character in text)
        {
            if (!IsWordBreak(character))
            {
                word.Append(character);
                continue;
            }
            if (word.Length > 0) yield return word.ToString();
            word.Clear();
        }
        if (word.Length > 0) yield return word.ToString();
    }

    private static bool IsIgnored(char character) =>
        character is >= '\u0300' and <= '\u036F' or ZeroWidthNonJoiner or ZeroWidthJoiner;

    private const char ZeroWidthNonJoiner = '\u200C';
    private const char ZeroWidthJoiner = '\u200D';

    private static bool IsWordBreak(char character) =>
        char.IsWhiteSpace(character) || char.IsPunctuation(character) || char.IsSymbol(character);
}
