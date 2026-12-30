namespace ItsNearby.Modules.Search;

/// <summary>A run of query words, by position.</summary>
internal readonly record struct TokenSpan(int Start, int Length)
{
    public int End => Start + Length;

    public bool IsInside(TokenSpan other) => Start >= other.Start && End <= other.End;

    public bool Contains(int index) => index >= Start && index < End;

    public IEnumerable<int> Indexes() => Enumerable.Range(Start, Length);
}

/// <summary>
/// One query being interpreted: its words, which of them are taken (by the place or a filler phrase), the vocabulary
/// and the settings. Built per query and never shared.
/// </summary>
internal sealed class QueryScan(
    IReadOnlyList<QueryToken> tokens, QueryVocabulary vocabulary, SearchQueryOptions options)
{
    /// <summary>The most words a vocabulary phrase is matched over ("hsr layout sector 2").</summary>
    public const int MaxPhraseWords = 4;

    /// <summary>A misspelling is only guessed for a sound key of at least this many characters.</summary>
    public const int MinSimilarKeyLength = 4;

    /// <summary>The first <see cref="SearchQueryOptions.MaxWords"/> words of a normalised query (DEC-097).</summary>
    public static QueryScan Of(string normalizedQuery, QueryVocabulary vocabulary, SearchQueryOptions options) =>
        new(QueryText.Tokenize(normalizedQuery).Take(options.MaxWords).ToList(), vocabulary, options);

    private readonly bool[] isTaken = new bool[tokens.Count];
    private readonly HashSet<string> matchedLocales = new(StringComparer.Ordinal);

    public IReadOnlyList<QueryToken> Tokens => tokens;

    public QueryVocabulary Vocabulary => vocabulary;

    public SearchQueryOptions Options => options;

    /// <summary>The locales of the vocabulary terms the query matched, for its detected locale.</summary>
    public IReadOnlySet<string> MatchedLocales => matchedLocales;

    public void NoteMatchedLocale(string locale) => matchedLocales.Add(locale);

    public bool IsTaken(int index) => isTaken[index];

    public bool IsFree(TokenSpan span)
    {
        for (var index = span.Start; index < span.End; index++)
        {
            if (isTaken[index]) return false;
        }
        return true;
    }

    public void Take(TokenSpan span)
    {
        for (var index = span.Start; index < span.End; index++) isTaken[index] = true;
    }

    public string TextOf(TokenSpan span) =>
        string.Join(' ', tokens.Skip(span.Start).Take(span.Length).Select(token => token.Text));

    /// <summary>
    /// Every run of 1 to <see cref="MaxPhraseWords"/> words not taken, longest first at each position. Read lazily, so
    /// words taken while the runs are read are skipped.
    /// </summary>
    public IEnumerable<TokenSpan> FreeSpans()
    {
        for (var start = 0; start < tokens.Count; start++)
        {
            for (var length = Math.Min(MaxPhraseWords, tokens.Count - start); length >= 1; length--)
            {
                var span = new TokenSpan(start, length);
                if (IsFree(span)) yield return span;
            }
        }
    }

    /// <summary>The longest free run from <paramref name="start"/> that <paramref name="isMatch"/> accepts.</summary>
    public TokenSpan? LongestFreeSpanAt(int start, Func<TokenSpan, bool> isMatch)
    {
        for (var length = Math.Min(MaxPhraseWords, tokens.Count - start); length >= 1; length--)
        {
            var span = new TokenSpan(start, length);
            if (IsFree(span) && isMatch(span)) return span;
        }
        return null;
    }
}
