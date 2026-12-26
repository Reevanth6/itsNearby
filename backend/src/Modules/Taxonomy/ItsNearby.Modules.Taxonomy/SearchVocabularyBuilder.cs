using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Search's vocabulary (ST-031, ST-032) from a snapshot: only visible categories, as category search offers (DEC-010),
/// with their parents and freshness windows, every gazetteer locality and the active synonyms. Categories are in id
/// order, so two builds of one taxonomy are equal.
/// </summary>
internal static class SearchVocabularyBuilder
{
    /// <summary>What a category inherits, by the snapshot's rules.</summary>
    internal sealed record InheritedFacts(
        Func<CategoryEntry, CategoryFreshness> FreshnessOf,
        Func<CategoryEntry, IReadOnlyList<AttributeRow>> AttributesOf);

    public static SearchVocabulary Build(IEnumerable<CategoryEntry> visibleCategories,
        ILookup<Guid, AliasRow> aliasesByCategory, TaxonomyRows rows, InheritedFacts inherited,
        CategoryFreshness defaultFreshness)
    {
        var rentedItemsByCategory = rows.RentedItems.ToLookup(item => item.CategoryId,
            item => new VocabularyRentedItem(item.Locale, item.TermNormalized, item.IsHome));
        return new SearchVocabulary(
            visibleCategories.OrderBy(entry => entry.Id)
                .Select(entry => CategoryOf(entry, aliasesByCategory[entry.Id], inherited.FreshnessOf(entry)) with
                {
                    RentedItems = rentedItemsByCategory[entry.Id].ToList(),
                    IsStay = inherited.AttributesOf(entry).Any(attribute => attribute.Key == StayCategories.MarkerKey)
                }).ToList(),
            rows.Localities.Select(LocalityOf).ToList(),
            rows.Synonyms.Select(SynonymOf).ToList(),
            defaultFreshness);
    }

    private static VocabularyCategory CategoryOf(CategoryEntry entry, IEnumerable<AliasRow> aliases,
        CategoryFreshness freshness) =>
        new(entry.Id, entry.Row.Kind, entry.Row.NameEn, entry.Row.NameKn,
            aliases.Select(alias => new VocabularyAlias(alias.Locale, alias.Alias)).ToList(), entry.Row.ParentId,
            freshness)
        { Slug = entry.Row.Slug };

    private static VocabularyLocality LocalityOf(LocalityRow row) =>
        new(row.Id, row.NameEn, row.NameKn, row.Aliases, row.Lat, row.Lon, row.IsPriorityNeighborhood,
            LocalityIndex.KindRankOf(row))
        { Slug = row.Slug };

    private static VocabularySynonym SynonymOf(SynonymRow row) =>
        new(row.Locale, row.TermNormalized, row.ExpandsTo, row.Kind);
}

/// <summary>The search vocabulary from the cached taxonomy snapshot (ARC-01.4): one instance per snapshot.</summary>
public sealed class TaxonomySearchVocabulary(TaxonomyCache cache) : ISearchVocabularySource
{
    public async Task<SearchVocabulary> GetAsync(CancellationToken ct) => (await cache.GetAsync(ct)).SearchVocabulary;
}
