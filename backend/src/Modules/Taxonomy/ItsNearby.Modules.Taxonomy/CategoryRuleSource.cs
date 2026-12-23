using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// Taxonomy's answer to <see cref="ICategoryRuleSource"/> (ST-060 design §11): each visible category's effective
/// profile, attributes and freshness windows from the cached snapshot. The rules of a category are computed when asked;
/// the snapshot is immutable, so a rule book never changes under its reader.
/// </summary>
public sealed class CategoryRuleSource(TaxonomyCache cache) : ICategoryRuleSource
{
    public async Task<CategoryRuleBook> GetAsync(CancellationToken ct)
    {
        var snapshot = await cache.GetAsync(ct);
        return new CategoryRuleBook(categoryId => RulesOf(snapshot, categoryId),
            snapshot.SearchVocabulary.DefaultFreshness);
    }

    internal static CategoryRules? RulesOf(TaxonomySnapshot snapshot, Guid categoryId)
    {
        if (snapshot.Find(categoryId) is not { } category) return null;
        var profile = snapshot.ProfileOf(category);
        return new CategoryRules(category.Id, category.Row.NameEn, category.Row.Kind, profile.AllowedPriceTypes,
            profile.IsStockTracked, profile.IsDirectoryOnly, profile.IsRestricted, profile.AreBatchesAllowed,
            profile.IsClosedToBusinesses,
            snapshot.AttributesOf(category).Select(attribute => new AttributeRule(attribute.Key, attribute.DataType,
                attribute.EnumValues, attribute.IsRequired, attribute.IsIdentity)).ToList(),
            snapshot.FreshnessOf(category));
    }
}
