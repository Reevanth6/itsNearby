using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Search's vocabulary (ST-031) from a snapshot: only visible categories, as category search offers (DEC-010), every
/// gazetteer locality and the active synonyms. Categories are in id order, so two builds of one taxonomy are equal.
/// </summary>
internal static class SearchVocabularyBuilder
{
    public static SearchVocabulary Build(
        IEnumerable<CategoryEntry> visibleCategories, ILookup<Guid, AliasRow> aliasesByCategory, TaxonomyRows rows) =>
        new(
            visibleCategories.OrderBy(entry => entry.Id).Select(entry => CategoryOf(entry, aliasesByCategory)).ToList(),
            rows.Localities.Select(LocalityOf).ToList(),
            rows.Synonyms.Select(SynonymOf).ToList());

    private static VocabularyCategory CategoryOf(CategoryEntry entry, ILookup<Guid, AliasRow> aliasesByCategory) =>
        new(entry.Id, entry.Row.Kind, entry.Row.NameEn, entry.Row.NameKn,
            aliasesByCategory[entry.Id].Select(alias => new VocabularyAlias(alias.Locale, alias.Alias)).ToList());

    private static VocabularyLocality LocalityOf(LocalityRow row) =>
        new(row.Id, row.NameEn, row.NameKn, row.Aliases, row.Lat, row.Lon, row.IsPriorityNeighborhood,
            LocalityIndex.KindRankOf(row));

    private static VocabularySynonym SynonymOf(SynonymRow row) =>
        new(row.Locale, row.TermNormalized, row.ExpandsTo, row.Kind);
}

/// <summary>The search vocabulary from the cached taxonomy snapshot (ARC-01.4): one instance per snapshot.</summary>
public sealed class TaxonomySearchVocabulary(TaxonomyCache cache) : ISearchVocabularySource
{
    public async Task<SearchVocabulary> GetAsync(CancellationToken ct) => (await cache.GetAsync(ct)).SearchVocabulary;
}
