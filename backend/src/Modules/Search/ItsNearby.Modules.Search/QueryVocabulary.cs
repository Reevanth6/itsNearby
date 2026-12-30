using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>A category name or alias, and its locale (en, kn, kn-Latn or mixed).</summary>
public sealed record CategoryTerm(VocabularyCategory Category, string Locale);

/// <summary>Something a category rents out (ST-113), its locale, and whether it is a home.</summary>
public sealed record RentedItemTerm(VocabularyCategory Category, string Locale, bool IsHome);

/// <summary>A locality's name or alias, and its locale (en or kn; aliases count as en).</summary>
public sealed record LocalityTerm(VocabularyLocality Locality, string Locale);

/// <summary>
/// Taxonomy's search vocabulary prepared for query understanding (ST-031): every term normalised as queries are
/// (<see cref="QueryText.Normalize"/>) and indexed for matching; and for retrieval (ST-032), categories and localities
/// by id and each category with the categories below it; and for typeahead (ST-033), every name by its word starts.
/// Built once per taxonomy snapshot and immutable, so queries share it without locks.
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
        RentalWords = SynonymIndex(source.Synonyms.Where(synonym => synonym.Kind == SynonymKinds.Rental));
        RentedItems = new TermIndex<RentedItemTerm>(source.Categories.SelectMany(RentedItemsOf));
        ShopWords = source.Synonyms.Where(synonym => synonym.Kind == SynonymKinds.Shop)
            .ToLookup(synonym => QueryText.Normalize(synonym.Term), synonym => synonym.Locale,
                StringComparer.Ordinal);
        Expansions = SynonymIndex(source.Synonyms.Where(synonym =>
            synonym.Kind is not (SynonymKinds.Filler or SynonymKinds.Rental or SynonymKinds.Shop)));
        CatalogWords = new CatalogWords(source);
        CategoriesById = source.Categories.ToDictionary(category => category.Id);
        LocalitiesById = source.Localities.ToDictionary(locality => locality.Id);
        categoryTrees = CategoryTreesOf(source.Categories);
        StockWindows = StockWindowsOf(source);
        Suggestions = SuggestionIndex.Of(source);
    }

    /// <summary>The vocabulary this was built from: a new one means the taxonomy reloaded.</summary>
    public SearchVocabulary Source { get; }

    public TermIndex<CategoryTerm> Categories { get; }

    public TermIndex<LocalityTerm> Localities { get; }

    /// <summary>"near me"-type phrases (01 §3.2 step 5a).</summary>
    public TermIndex<VocabularySynonym> Fillers { get; }

    /// <summary>"on rent"-type phrases (ST-113), to match by exact text.</summary>
    public TermIndex<VocabularySynonym> RentalWords { get; }

    /// <summary>What the categories rent out (ST-113): read only beside a rental word.</summary>
    public TermIndex<RentedItemTerm> RentedItems { get; }

    /// <summary>
    /// "Shop", "store" and the like (BUG-012), each with its locales, to match by exact text: "stove" sounds like none.
    /// </summary>
    public ILookup<string, string> ShopWords { get; }

    /// <summary>Joined/split forms, synonyms, transliterations, spellings, brands and units (steps 5b and 6).</summary>
    public TermIndex<VocabularySynonym> Expansions { get; }

    /// <summary>Every word the catalog's terms are made of (BUG-007).</summary>
    public CatalogWords CatalogWords { get; }

    /// <summary>The visible categories by id.</summary>
    public IReadOnlyDictionary<Guid, VocabularyCategory> CategoriesById { get; }

    /// <summary>The gazetteer localities by id.</summary>
    public IReadOnlyDictionary<Guid, VocabularyLocality> LocalitiesById { get; }

    /// <summary>
    /// Stock windows of the categories whose window isn't the platform default (inStockOnly, 01 §3.5); every other
    /// category uses the default. Built once per snapshot.
    /// </summary>
    public IReadOnlyDictionary<Guid, TimeSpan> StockWindows { get; }

    /// <summary>The names typeahead completes to (SRCH-01.2, ST-033).</summary>
    public SuggestionIndex Suggestions { get; }

    private readonly Dictionary<Guid, Guid[]> categoryTrees;

    /// <summary>
    /// A category and every visible category below it, the category first: searching for "Plumbing" finds what is filed
    /// under "Tap repair" too. An unknown id is a tree of its own.
    /// </summary>
    public IReadOnlyList<Guid> CategoryTreeOf(Guid categoryId) =>
        categoryTrees.TryGetValue(categoryId, out var tree) ? tree : [categoryId];

    private static Dictionary<Guid, TimeSpan> StockWindowsOf(SearchVocabulary source)
    {
        var defaultWindow = source.DefaultFreshness.StockFreshFor;
        return source.Categories.Where(category => category.Freshness.StockFreshFor != defaultWindow)
            .ToDictionary(category => category.Id, category => category.Freshness.StockFreshFor);
    }

    /// <summary>Each category's tree, built once from the parents (a visible category's parent is visible).</summary>
    private static Dictionary<Guid, Guid[]> CategoryTreesOf(IReadOnlyList<VocabularyCategory> categories)
    {
        var childrenByParent = categories.Where(category => category.ParentId.HasValue)
            .ToLookup(category => category.ParentId.GetValueOrDefault(), category => category.Id);
        IEnumerable<Guid> TreeOf(Guid id) => childrenByParent[id].SelectMany(TreeOf).Prepend(id);
        return categories.ToDictionary(category => category.Id, category => TreeOf(category.Id).ToArray());
    }

    private static IEnumerable<(string, CategoryTerm)> TermsOf(VocabularyCategory category)
    {
        yield return (QueryText.Normalize(category.NameEn), new CategoryTerm(category, English));
        if (category.NameKn is { } nameKn)
            yield return (QueryText.Normalize(nameKn), new CategoryTerm(category, Kannada));
        foreach (var alias in category.Aliases)
            yield return (QueryText.Normalize(alias.Text), new CategoryTerm(category, alias.Locale));
    }

    private static IEnumerable<(string, RentedItemTerm)> RentedItemsOf(VocabularyCategory category) =>
        category.RentedItems.Select(item =>
            (QueryText.Normalize(item.Term), new RentedItemTerm(category, item.Locale, item.IsHome)));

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
