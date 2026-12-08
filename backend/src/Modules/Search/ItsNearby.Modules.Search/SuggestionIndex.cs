using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The <c>kind</c> of a suggestion (SRCH-01.2, DEC-020). ITEM and PROVIDER come once real listings exist (DEC-020).
/// </summary>
public static class SuggestionKinds
{
    public const string Category = "CATEGORY";
    public const string Brand = "BRAND";
    public const string Locality = "LOCALITY";
    public const string Recent = "RECENT";
}

/// <summary>
/// What a suggestion completes to: a category, a brand or a locality, with its names. Among equally good completions
/// a lower <paramref name="Prominence"/> comes first (a top-level category before a sub-category; a priority
/// neighbourhood before a village).
/// </summary>
public sealed record SuggestionTarget(string Kind, Guid? Id, string NameEn, string? NameKn, int Prominence);

/// <summary>How the typed text matched a target's name or alias, best first.</summary>
public enum SuggestionMatch
{
    /// <summary>The name starts with the text: "plum" for "Plumbing".</summary>
    TextStart = 0,

    /// <summary>A later word of the name does: "rep" for "AC repair".</summary>
    TextWord = 1,

    /// <summary>
    /// The sound keys do, which crosses scripts and spellings: "nal" for "ನಲ್ಲಿ", "whitef" for "Whitefield".
    /// </summary>
    SoundStart = 2,

    /// <summary>A later word's sound key does.</summary>
    SoundWord = 3
}

/// <summary>
/// A target the typed text completes to: the best way it matched, whether through a name (not an alias), and the
/// length of the name or alias that matched (a shorter one is a closer completion).
/// </summary>
public sealed record SuggestionCandidate(SuggestionTarget Target, SuggestionMatch Match, bool IsName, int TermLength);

/// <summary>
/// The vocabulary's names prepared for typeahead (SRCH-01.2, 07 §2, ST-033): every category name and alias, locality
/// name and alias, and brand, by each word start of its normalised text and of its sound key, sorted for prefix
/// lookups by binary search. Built once per taxonomy snapshot with <see cref="QueryVocabulary"/> and immutable, so
/// requests share it without locks, and a taxonomy change replaces it (the suggestions' cache, 07 SQ-6).
/// </summary>
public sealed class SuggestionIndex
{
    private const int CategoryOrder = 0;
    private const int BrandOrder = 1;
    private const int LocalityOrder = 2;

    /// <summary>A priority neighbourhood (LOC-01.5) comes before any other locality, whatever its breadth.</summary>
    private const int NotPriorityNeighborhood = 100;

    private readonly PrefixTable textStarts;
    private readonly PrefixTable soundStarts;

    /// <param name="names">Each target with one of its names or aliases, as written.</param>
    public SuggestionIndex(IEnumerable<(SuggestionTarget Target, string Text, bool IsName)> names)
    {
        var textEntries = new List<(string, IndexedName)>();
        var soundEntries = new List<(string, IndexedName)>();
        foreach (var (target, text, isName) in names)
        {
            var normalized = QueryText.Normalize(text);
            if (normalized.Length == 0) continue;
            AddWordStarts(textEntries, normalized, new IndexedName(target, IsAtStart: true, isName, normalized.Length));
            AddWordStarts(soundEntries, SoundKey.Of(normalized),
                new IndexedName(target, IsAtStart: true, isName, normalized.Length));
        }
        textStarts = new PrefixTable(textEntries);
        soundStarts = new PrefixTable(soundEntries);
    }

    /// <summary>The categories, localities and brands of a vocabulary, with their names and aliases.</summary>
    public static SuggestionIndex Of(SearchVocabulary source) =>
        new(source.Categories.SelectMany(NamesOf)
            .Concat(source.Localities.SelectMany(NamesOf))
            .Concat(BrandNamesOf(source.Synonyms)));

    /// <summary>
    /// The targets <paramref name="normalizedText"/> (normalised by <see cref="QueryText.Normalize"/>) completes to,
    /// each once with its best match, best first: by match, a name before an alias, the shorter name, categories
    /// before brands before localities, prominence, then the English name and id so the order is stable.
    /// </summary>
    public IReadOnlyList<SuggestionCandidate> Find(string normalizedText)
    {
        var best = new Dictionary<SuggestionTarget, SuggestionCandidate>();
        Collect(textStarts.StartingWith(normalizedText), SuggestionMatch.TextStart, SuggestionMatch.TextWord, best);
        var soundKey = SoundKey.Of(normalizedText);
        if (soundKey.Length > 0)
            Collect(soundStarts.StartingWith(soundKey), SuggestionMatch.SoundStart, SuggestionMatch.SoundWord, best);
        return best.Values.Order(CandidateOrder.Instance).ToList();
    }

    private static void Collect(IEnumerable<IndexedName> names, SuggestionMatch atStart, SuggestionMatch atLaterWord,
        Dictionary<SuggestionTarget, SuggestionCandidate> best)
    {
        foreach (var name in names)
        {
            var candidate = new SuggestionCandidate(name.Target, name.IsAtStart ? atStart : atLaterWord, name.IsName,
                name.TermLength);
            var isBetter = !best.TryGetValue(name.Target, out var current)
                           || CandidateOrder.Instance.Compare(candidate, current) < 0;
            if (isBetter) best[name.Target] = candidate;
        }
    }

    /// <summary>"ac repair" is found by "ac r…" and by "rep…": one entry per word start.</summary>
    private static void AddWordStarts(List<(string, IndexedName)> entries, string text, IndexedName atStart)
    {
        if (text.Length == 0) return;
        entries.Add((text, atStart));
        for (var position = text.IndexOf(' '); position >= 0; position = text.IndexOf(' ', position + 1))
            entries.Add((text[(position + 1)..], atStart with { IsAtStart = false }));
    }

    /// <summary>A category as a suggestion: a top-level category is more prominent than a sub-category.</summary>
    internal static SuggestionTarget TargetOf(VocabularyCategory category) =>
        new(SuggestionKinds.Category, category.Id, category.NameEn, category.NameKn,
            Prominence: category.ParentId is null ? 0 : 1);

    /// <summary>A locality as a suggestion: a priority neighbourhood first, then the narrower place.</summary>
    internal static SuggestionTarget TargetOf(VocabularyLocality locality) =>
        new(SuggestionKinds.Locality, locality.Id, locality.NameEn, locality.NameKn,
            (locality.IsPriorityNeighborhood ? 0 : NotPriorityNeighborhood) + locality.BreadthRank);

    /// <summary>
    /// The brand a BRAND synonym (01 §3.2 step 6) names: the first form it expands to, else its term. Brands have no
    /// id or Kannada name yet.
    /// </summary>
    internal static SuggestionTarget BrandOf(VocabularySynonym synonym) =>
        new(SuggestionKinds.Brand, null,
            synonym.ExpandsTo.FirstOrDefault(form => QueryText.Normalize(form).Length > 0) ?? synonym.Term, null, 0);

    private static IEnumerable<(SuggestionTarget, string, bool)> NamesOf(VocabularyCategory category) =>
        NamesOf(TargetOf(category), category.NameKn, category.Aliases.Select(alias => alias.Text));

    private static IEnumerable<(SuggestionTarget, string, bool)> NamesOf(VocabularyLocality locality) =>
        NamesOf(TargetOf(locality), locality.NameKn, locality.Aliases);

    private static IEnumerable<(SuggestionTarget, string, bool)> NamesOf(SuggestionTarget target, string? nameKn,
        IEnumerable<string> aliases)
    {
        yield return (target, target.NameEn, true);
        if (nameKn is not null) yield return (target, nameKn, true);
        foreach (var alias in aliases) yield return (target, alias, false);
    }

    /// <summary>
    /// A brand is found by its BRAND synonyms' terms (often a misspelling or short form) and by the forms they expand
    /// to. Rows naming the same brand are one suggestion, named as the first row names it.
    /// </summary>
    private static IEnumerable<(SuggestionTarget, string, bool)> BrandNamesOf(IEnumerable<VocabularySynonym> synonyms)
    {
        var brands = new Dictionary<string, SuggestionTarget>(StringComparer.Ordinal);
        foreach (var synonym in synonyms.Where(synonym => synonym.Kind == SynonymKinds.Brand))
        {
            var named = BrandOf(synonym);
            var brandKey = QueryText.Normalize(named.NameEn);
            if (!brands.TryGetValue(brandKey, out var brand)) brands[brandKey] = brand = named;
            yield return (brand, synonym.Term, false);
            foreach (var form in synonym.ExpandsTo) yield return (brand, form, true);
        }
    }

    /// <summary>
    /// Equally good targets: categories before brands before localities, then by prominence, then by English name and
    /// id so the order is stable.
    /// </summary>
    internal static readonly IComparer<SuggestionTarget> TargetOrder =
        Comparer<SuggestionTarget>.Create(CompareTargets);

    private static int CompareTargets(SuggestionTarget left, SuggestionTarget right)
    {
        var byKind = KindOrderOf(left.Kind).CompareTo(KindOrderOf(right.Kind));
        if (byKind != 0) return byKind;
        var byProminence = left.Prominence.CompareTo(right.Prominence);
        if (byProminence != 0) return byProminence;
        var byEnglishName = string.CompareOrdinal(left.NameEn, right.NameEn);
        return byEnglishName != 0 ? byEnglishName : Nullable.Compare(left.Id, right.Id);
    }

    private static int KindOrderOf(string kind) => kind switch
    {
        SuggestionKinds.Category => CategoryOrder,
        SuggestionKinds.Brand => BrandOrder,
        _ => LocalityOrder
    };

    private sealed record IndexedName(SuggestionTarget Target, bool IsAtStart, bool IsName, int TermLength);

    private static class CandidateOrder
    {
        public static readonly IComparer<SuggestionCandidate> Instance = Comparer<SuggestionCandidate>.Create(Compare);

        private static int Compare(SuggestionCandidate left, SuggestionCandidate right)
        {
            var byMatch = left.Match.CompareTo(right.Match);
            if (byMatch != 0) return byMatch;
            var byName = right.IsName.CompareTo(left.IsName);
            if (byName != 0) return byName;
            var byLength = left.TermLength.CompareTo(right.TermLength);
            return byLength != 0 ? byLength : TargetOrder.Compare(left.Target, right.Target);
        }
    }

    /// <summary>Keys sorted by ordinal order, so the keys starting with a prefix are one run.</summary>
    private sealed class PrefixTable
    {
        private readonly string[] keys;
        private readonly IndexedName[] names;

        public PrefixTable(List<(string Key, IndexedName Name)> entries)
        {
            entries.Sort((left, right) => string.CompareOrdinal(left.Key, right.Key));
            keys = entries.Select(entry => entry.Key).ToArray();
            names = entries.Select(entry => entry.Name).ToArray();
        }

        public IEnumerable<IndexedName> StartingWith(string prefix)
        {
            for (var position = FirstNotBefore(prefix);
                 position < keys.Length && keys[position].StartsWith(prefix, StringComparison.Ordinal);
                 position++)
            {
                yield return names[position];
            }
        }

        /// <summary>
        /// The first key not ordered before <paramref name="prefix"/>; Array.BinarySearch may land on any of several
        /// equal keys.
        /// </summary>
        private int FirstNotBefore(string prefix)
        {
            var low = 0;
            var high = keys.Length;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (string.CompareOrdinal(keys[middle], prefix) < 0) low = middle + 1;
                else high = middle;
            }
            return low;
        }
    }
}
