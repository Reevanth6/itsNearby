namespace ItsNearby.Modules.Search;

/// <summary>How a piece of a query matched a vocabulary term, strongest last.</summary>
public enum TermMatchStrength
{
    /// <summary>The sound keys are alike but not equal ("whitfield" for "whitefield").</summary>
    Similar = 1,

    /// <summary>The sound keys are equal: a spelling variant, or the other script ("nali" for "ನಲ್ಲಿ").</summary>
    Sound = 2,

    /// <summary>The normalised text is equal.</summary>
    Exact = 3
}

/// <summary>A term a piece of a query matched, how, and their sound keys' similarity (1 for exact or sound).</summary>
public sealed record TermMatch<T>(T Payload, string TermText, TermMatchStrength Strength, double Similarity);

/// <summary>
/// Vocabulary terms (category names and aliases, localities, synonyms) prepared for matching pieces of a query:
/// by normalised text, by sound key, and by the trigram similarity of sound keys through an inverted index, so a
/// misspelling doesn't need a scan of every term. Immutable once built, so queries share it without locks.
/// </summary>
public sealed class TermIndex<T>
{
    /// <summary>
    /// The terms of a text or trigram not indexed: one shared empty list, so a miss allocates nothing.
    /// </summary>
    private static readonly List<IndexedTerm> NoTerms = [];

    private readonly Dictionary<string, List<IndexedTerm>> termsByText = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<IndexedTerm>> termsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<IndexedTerm>> termsByKeyTrigram = new(StringComparer.Ordinal);

    /// <param name="terms">Each term's text, already normalised by <see cref="QueryText.Normalize"/>.</param>
    public TermIndex(IEnumerable<(string Text, T Payload)> terms)
    {
        foreach (var (text, payload) in terms.Where(term => term.Text.Length > 0))
        {
            var key = SoundKey.Of(text);
            var indexed = new IndexedTerm(text, key, Trigrams.Of(key), payload);
            Add(termsByText, text, indexed);
            Add(termsByKey, key, indexed);
            foreach (var trigram in indexed.KeyTrigrams) Add(termsByKeyTrigram, trigram, indexed);
        }
    }

    /// <summary>
    /// The terms <paramref name="text"/> (normalised) matches, the strongest match per term. Similar matches need a
    /// key of at least <paramref name="minSimilarKeyLength"/> characters and a similarity of at least
    /// <paramref name="minSimilarity"/>.
    /// </summary>
    public IReadOnlyList<TermMatch<T>> Match(string text, double minSimilarity, int minSimilarKeyLength)
    {
        var key = SoundKey.Of(text);
        var matches = ExactOrSound(text, key);
        if (key.Length >= minSimilarKeyLength) AddSimilar(key, minSimilarity, matches);
        return matches.Values.ToList();
    }

    /// <summary>The terms <paramref name="text"/> (normalised) matches by text or sound key only.</summary>
    public IReadOnlyList<TermMatch<T>> MatchExactOrSound(string text) =>
        ExactOrSound(text, SoundKey.Of(text)).Values.ToList();

    private Dictionary<IndexedTerm, TermMatch<T>> ExactOrSound(string text, string key)
    {
        var matches = new Dictionary<IndexedTerm, TermMatch<T>>(ReferenceEqualityComparer.Instance);
        foreach (var term in termsByText.GetValueOrDefault(text, NoTerms))
            matches[term] = new TermMatch<T>(term.Payload, term.Text, TermMatchStrength.Exact, 1);
        foreach (var term in termsByKey.GetValueOrDefault(key, NoTerms))
            matches.TryAdd(term, new TermMatch<T>(term.Payload, term.Text, TermMatchStrength.Sound, 1));
        return matches;
    }

    private void AddSimilar(string key, double minSimilarity, Dictionary<IndexedTerm, TermMatch<T>> matches)
    {
        var keyTrigrams = Trigrams.Of(key);
        var sharedByTerm = new Dictionary<IndexedTerm, int>(ReferenceEqualityComparer.Instance);
        foreach (var trigram in keyTrigrams)
        {
            foreach (var term in termsByKeyTrigram.GetValueOrDefault(trigram, NoTerms))
                sharedByTerm[term] = sharedByTerm.GetValueOrDefault(term) + 1;
        }
        foreach (var (term, shared) in sharedByTerm)
        {
            var similarity = (double)shared / (keyTrigrams.Count + term.KeyTrigrams.Count - shared);
            if (similarity >= minSimilarity)
                matches.TryAdd(term, new TermMatch<T>(term.Payload, term.Text, TermMatchStrength.Similar, similarity));
        }
    }

    private static void Add(Dictionary<string, List<IndexedTerm>> index, string key, IndexedTerm term)
    {
        if (!index.TryGetValue(key, out var terms)) index[key] = terms = [];
        terms.Add(term);
    }

    private sealed record IndexedTerm(string Text, string Key, IReadOnlySet<string> KeyTrigrams, T Payload);
}

/// <summary>pg_trgm's trigrams: each word padded with two spaces before and one after, every 3 characters.</summary>
public static class Trigrams
{
    public static IReadOnlySet<string> Of(string text)
    {
        var trigrams = new HashSet<string>(StringComparer.Ordinal);
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var padded = "  " + word + " ";
            for (var start = 0; start + 3 <= padded.Length; start++) trigrams.Add(padded.Substring(start, 3));
        }
        return trigrams;
    }
}
