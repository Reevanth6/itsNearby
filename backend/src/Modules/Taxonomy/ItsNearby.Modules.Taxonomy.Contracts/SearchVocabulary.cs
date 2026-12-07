namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>
/// The taxonomy's words for query understanding (01 §3.2 steps 4–6, ST-031): what Search needs to find categories,
/// localities and synonyms in a query. Taxonomy serves it from its in-memory snapshot (ARC-01.4), so a vocabulary
/// is replaced, never changed: the same instance comes back until the taxonomy reloads.
/// </summary>
public interface ISearchVocabularySource
{
    Task<SearchVocabulary> GetAsync(CancellationToken ct);
}

/// <summary>Visible categories, every gazetteer locality and the active synonyms (03 §3.3).</summary>
public sealed record SearchVocabulary(
    IReadOnlyList<VocabularyCategory> Categories,
    IReadOnlyList<VocabularyLocality> Localities,
    IReadOnlyList<VocabularySynonym> Synonyms);

/// <summary>A visible category, its kind (PRODUCT, SERVICE or MIXED), its names and its aliases.</summary>
public sealed record VocabularyCategory(
    Guid Id, string Kind, string NameEn, string? NameKn, IReadOnlyList<VocabularyAlias> Aliases);

/// <summary>An alias with its locale: en, kn, kn-Latn (Kannada in Latin letters) or mixed (03 §3.3).</summary>
public sealed record VocabularyAlias(string Locale, string Text);

/// <summary>
/// A gazetteer locality (LOC-01.5) and its centroid. <paramref name="BreadthRank"/> orders same-named localities as
/// locality search does (DEC-014): 0 is the broadest kind (a suburb), higher is narrower (a hamlet).
/// </summary>
public sealed record VocabularyLocality(
    Guid Id,
    string NameEn,
    string? NameKn,
    IReadOnlyList<string> Aliases,
    double Lat,
    double Lon,
    bool IsPriorityNeighborhood,
    int BreadthRank);

/// <summary>
/// An active <c>taxonomy.search_synonyms</c> row (01 §3.2 steps 5a, 5b and 6): a FILLER expands to nothing; a
/// COMPOUND to the joined or split form; a SYNONYM, TRANSLITERATION, SPELLING, BRAND or UNIT to equivalent terms.
/// </summary>
public sealed record VocabularySynonym(string Locale, string Term, IReadOnlyList<string> ExpandsTo, string Kind);

/// <summary>The <c>categories.kind</c> values (03 §3.3).</summary>
public static class CategoryKinds
{
    public const string Product = "PRODUCT";
    public const string Service = "SERVICE";
    public const string Mixed = "MIXED";
}

/// <summary>The <c>search_synonyms.kind</c> values (03 §3.3, migration 0006).</summary>
public static class SynonymKinds
{
    public const string Synonym = "SYNONYM";
    public const string Transliteration = "TRANSLITERATION";
    public const string Spelling = "SPELLING";
    public const string Brand = "BRAND";
    public const string Unit = "UNIT";
    public const string Compound = "COMPOUND";
    public const string Filler = "FILLER";
}
