namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>
/// The taxonomy as Search needs it: the words to find categories, localities and synonyms in a query (01 §3.2 steps
/// 4–6, ST-031), and the category tree and freshness windows for retrieval and ranking (ST-032). Taxonomy serves it
/// from its in-memory snapshot (ARC-01.4), so a vocabulary is replaced, never changed: the same instance comes back
/// until the taxonomy reloads.
/// </summary>
public interface ISearchVocabularySource
{
    Task<SearchVocabulary> GetAsync(CancellationToken ct);
}

/// <summary>
/// Visible categories, every gazetteer locality, the active synonyms (03 §3.3) and the platform's default freshness
/// windows, for a document whose categories aren't visible.
/// </summary>
public sealed record SearchVocabulary(
    IReadOnlyList<VocabularyCategory> Categories,
    IReadOnlyList<VocabularyLocality> Localities,
    IReadOnlyList<VocabularySynonym> Synonyms,
    CategoryFreshness DefaultFreshness);

/// <summary>
/// A visible category, its kind (PRODUCT, SERVICE or MIXED), its names and aliases, its parent (null for a root;
/// a visible category's parent is visible too) and how long its offers' facts stay fresh.
/// </summary>
public sealed record VocabularyCategory(
    Guid Id,
    string Kind,
    string NameEn,
    string? NameKn,
    IReadOnlyList<VocabularyAlias> Aliases,
    Guid? ParentId,
    CategoryFreshness Freshness)
{
    /// <summary>
    /// The category's URL key (ST-042); Taxonomy always sets it, test vocabularies may leave it empty.
    /// </summary>
    public string Slug { get; init; } = "";

    /// <summary>What people ask to rent from it (ST-113); read only in a query with a rental word.</summary>
    public IReadOnlyList<VocabularyRentedItem> RentedItems { get; init; } = [];

    /// <summary>A PG, hostel or service apartment (<see cref="StayCategories"/>, ST-114).</summary>
    public bool IsStay { get; init; }
}

/// <summary>
/// Something a category rents out (03 §3.3 <c>taxonomy.category_rented_items</c>): "sofa". A home is a house, flat or
/// room, which are never listed one by one (08 §5 Q5).
/// </summary>
public sealed record VocabularyRentedItem(string Locale, string Term, bool IsHome);

/// <summary>
/// How long a category's offer facts stay fresh (01 §5.4, CAT-06, 07 SD-6): each field's window comes from the
/// category, else its nearest ancestor that sets it, else the platform default (03 §3.3
/// <c>taxonomy.freshness_policies</c>). A fact is AGING up to twice its window and STALE after that.
/// </summary>
public sealed record CategoryFreshness(TimeSpan PriceFreshFor, TimeSpan StockFreshFor, TimeSpan ServiceDetailsFreshFor)
{
    /// <summary>
    /// How long a rental's "available now" is current (DEC-086). It has no AGING: after it, the item isn't available.
    /// </summary>
    public TimeSpan AvailabilityFreshFor { get; init; } = TimeSpan.FromDays(5);
}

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
    int BreadthRank)
{
    /// <summary>
    /// The locality's URL key (ST-042); Taxonomy always sets it, test vocabularies may leave it empty.
    /// </summary>
    public string Slug { get; init; } = "";
}

/// <summary>
/// An active <c>taxonomy.search_synonyms</c> row (01 §3.2 steps 5a to 5d and 6): a FILLER, a RENTAL ("on rent",
/// ST-113) and a SHOP ("store", DEC-110) expand to nothing; a COMPOUND to the joined or split form; a SYNONYM,
/// TRANSLITERATION, SPELLING, BRAND or UNIT to equivalent terms.
/// </summary>
public sealed record VocabularySynonym(string Locale, string Term, IReadOnlyList<string> ExpandsTo, string Kind);

/// <summary>The <c>categories.kind</c> values (03 §3.3).</summary>
public static class CategoryKinds
{
    public const string Product = "PRODUCT";
    public const string Service = "SERVICE";
    public const string Mixed = "MIXED";
}

/// <summary>The <c>freshness_policies.field</c> values (03 §3.3).</summary>
public static class FreshnessFields
{
    public const string Price = "PRICE";
    public const string Stock = "STOCK";
    public const string ServiceDetails = "SERVICE_DETAILS";
    public const string Availability = "AVAILABILITY";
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
    public const string Rental = "RENTAL";
    public const string Shop = "SHOP";
}
