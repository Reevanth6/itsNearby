using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>A category name or alias, and its locale (en, kn, kn-Latn or mixed).</summary>
public sealed record CategoryTerm(VocabularyCategory Category, string Locale);

/// <summary>A locality's name or alias, and its locale (en or kn; aliases count as en).</summary>
public sealed record LocalityTerm(VocabularyLocality Locality, string Locale);

/// <summary>
/// Taxonomy's search vocabulary prepared for query understanding (ST-031): every term normalised as queries are
/// (<see cref="QueryText.Normalize"/>) and indexed for matching. Built once per taxonomy snapshot and immutable, so
/// queries share it without locks.
/// </summary>
public sealed class QueryVocabulary
{
    public const string English = "en";
    public const string Kannada = "kn";
    public const string KannadaInLatin = "kn-Latn";

    /// <summary>A query with words in both scripts.</summary>
    public const string MixedScripts = "mixed";

    public QueryVocabulary(SearchVocabulary source)
    {
        Source = source;
        Categories = new TermIndex<CategoryTerm>(source.Categories.SelectMany(TermsOf));
        Localities = new TermIndex<LocalityTerm>(source.Localities.SelectMany(TermsOf));
        Fillers = SynonymIndex(source.Synonyms.Where(synonym => synonym.Kind == SynonymKinds.Filler));
        Expansions = SynonymIndex(source.Synonyms.Where(synonym => synonym.Kind != SynonymKinds.Filler));
    }

    /// <summary>The vocabulary this was built from: a new one means the taxonomy reloaded.</summary>
    public SearchVocabulary Source { get; }

    public TermIndex<CategoryTerm> Categories { get; }

    public TermIndex<LocalityTerm> Localities { get; }

    /// <summary>"near me"-type phrases (01 §3.2 step 5a).</summary>
    public TermIndex<VocabularySynonym> Fillers { get; }

    /// <summary>Joined/split forms, synonyms, transliterations, spellings, brands and units (steps 5b and 6).</summary>
    public TermIndex<VocabularySynonym> Expansions { get; }

    private static IEnumerable<(string, CategoryTerm)> TermsOf(VocabularyCategory category)
    {
        yield return (QueryText.Normalize(category.NameEn), new CategoryTerm(category, English));
        if (category.NameKn is { } nameKn)
            yield return (QueryText.Normalize(nameKn), new CategoryTerm(category, Kannada));
        foreach (var alias in category.Aliases)
            yield return (QueryText.Normalize(alias.Text), new CategoryTerm(category, alias.Locale));
    }

    private static IEnumerable<(string, LocalityTerm)> TermsOf(VocabularyLocality locality)
    {
        yield return (QueryText.Normalize(locality.NameEn), new LocalityTerm(locality, English));
        if (locality.NameKn is { } nameKn)
            yield return (QueryText.Normalize(nameKn), new LocalityTerm(locality, Kannada));
        foreach (var alias in locality.Aliases)
            yield return (QueryText.Normalize(alias), new LocalityTerm(locality, English));
    }

    private static TermIndex<VocabularySynonym> SynonymIndex(IEnumerable<VocabularySynonym> synonyms) =>
        new(synonyms.Select(synonym => (QueryText.Normalize(synonym.Term), synonym)));
}
