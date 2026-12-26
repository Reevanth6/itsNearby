namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>
/// The rules an offer in a category must follow (ST-060 design §11, 08 §2): from the category's effective behaviour
/// profile, after inheritance (08 §1.6). Taxonomy serves them from its in-memory snapshot (ARC-01.4), so a profile edit
/// reaches offer writes within <c>Taxonomy:CacheSeconds</c> (stated, design §11).
/// </summary>
public interface ICategoryRuleSource
{
    Task<CategoryRuleBook> GetAsync(CancellationToken ct);
}

/// <summary>
/// The rules of every visible category at one moment; a hidden or unknown category has none, and its offers' facts
/// use the platform's default freshness windows.
/// </summary>
public sealed class CategoryRuleBook(Func<Guid, CategoryRules?> rulesOf, CategoryFreshness defaultFreshness)
{
    public CategoryFreshness DefaultFreshness => defaultFreshness;

    /// <summary>The category's rules, or null when it isn't visible (hidden, inactive, or never existed).</summary>
    public CategoryRules? Find(Guid categoryId) => rulesOf(categoryId);
}

/// <summary>
/// One visible category's rules. An empty <paramref name="AllowedPriceTypes"/> means the category takes no prices
/// (08 §5 Q4 lawyers, Q11 banks). <paramref name="IsClosedToBusinesses"/> means that no business can enter it yet
/// (ST-064, DEC-078); <paramref name="Name"/> is the English name, to say which one.
/// </summary>
public sealed record CategoryRules(
    Guid CategoryId,
    string Name,
    string Kind,
    IReadOnlyList<string> AllowedPriceTypes,
    bool IsStockTracked,
    bool IsDirectoryOnly,
    bool IsRestricted,
    bool AreBatchesAllowed,
    bool IsClosedToBusinesses,
    IReadOnlyList<AttributeRule> Attributes,
    CategoryFreshness Freshness);

/// <summary>
/// An attribute an offer in the category may carry (03 §3.3 <c>attribute_definitions</c>): its key, data type (TEXT,
/// NUMBER, BOOLEAN, ENUM, UNIT_NUMBER), enum codes, and whether it is required or part of the item's identity.
/// </summary>
public sealed record AttributeRule(
    string Key,
    string DataType,
    IReadOnlyList<string>? EnumValues,
    bool IsRequired,
    bool IsIdentity);

/// <summary>
/// A category whose offers are places to stay (ST-114): one that defines <see cref="MarkerKey"/>, so another is a
/// migration's row. Catalog, Provider and Search go by this one fact.
/// </summary>
public static class StayCategories
{
    public const string MarkerKey = "stay_food";
}

/// <summary>The <c>attribute_definitions.data_type</c> values (03 §3.3).</summary>
public static class AttributeDataTypes
{
    public const string Text = "TEXT";
    public const string Number = "NUMBER";
    public const string Boolean = "BOOLEAN";
    public const string Enum = "ENUM";
    public const string UnitNumber = "UNIT_NUMBER";
}
