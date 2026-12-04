namespace ItsNearby.Modules.Taxonomy;

/// <summary>A visible category and the names and aliases it can be found by.</summary>
public sealed record CategoryEntry(CategoryRow Row, IReadOnlyList<SearchableText> SearchTexts)
{
    public Guid Id => Row.Id;
}

/// <summary>The effective behaviour profile of a category after inheritance (08 §1.6, §2; DEC-010).</summary>
public sealed record CategoryProfile(
    string TypicalLocationType,
    IReadOnlyList<string> AllowedLocationTypes,
    IReadOnlyList<string> AllowedPriceTypes,
    string? RequiredCredential,
    bool IsStockTracked,
    bool IsRestricted,
    bool IsDirectoryOnly,
    bool AreReviewsEnabled,
    IReadOnlyList<string> ReviewDimensions,
    bool ArePromotionsAllowed);

/// <summary>
/// The whole taxonomy in memory (ARC-01.4, DEC-010). Only visible categories are reachable: a category is visible
/// when it, every ancestor and its cluster are active. Immutable, so requests share it without locks.
/// </summary>
public sealed class TaxonomySnapshot
{
    /// <summary>The stored marker for "no credential needed" (migration 0013); the API shows it as null.</summary>
    public const string NoCredential = "NONE";

    private readonly Dictionary<Guid, CategoryEntry> visible;
    private readonly ILookup<Guid?, CategoryEntry> childrenByParent;
    private readonly Dictionary<string, ClusterRow> clustersByCode;
    private readonly HashSet<string> clusterCodesInUse;
    private readonly Dictionary<Guid, ProfileRow> profilesByCategory;
    private readonly ProfileRow defaultProfile;
    private readonly ILookup<Guid, AttributeRow> attributesByCategory;
    private readonly double misspellingThreshold;

    private TaxonomySnapshot(TaxonomyRows rows, double misspellingThreshold)
    {
        this.misspellingThreshold = misspellingThreshold;
        clustersByCode = rows.Clusters.ToDictionary(cluster => cluster.Code);
        var aliasesByCategory = rows.Aliases.ToLookup(alias => alias.CategoryId, alias => alias.Alias);
        var allCategories = rows.Categories.ToDictionary(category => category.Id);
        visible = rows.Categories
            .Where(category => IsVisible(category, allCategories))
            .Select(category => new CategoryEntry(category, SearchTextsOf(category, aliasesByCategory[category.Id])))
            .ToDictionary(entry => entry.Id);
        childrenByParent = visible.Values.OrderBy(entry => entry.Row.SortOrder).ThenBy(entry => entry.Row.Slug)
            .ToLookup(entry => entry.Row.ParentId);
        clusterCodesInUse = visible.Values.Select(entry => entry.Row.Cluster).OfType<string>().ToHashSet();
        profilesByCategory = rows.Profiles.Where(profile => profile.CategoryId.HasValue)
            .ToDictionary(profile => profile.CategoryId!.Value);
        defaultProfile = rows.Profiles.SingleOrDefault(profile => profile.CategoryId is null)
            ?? throw new InvalidOperationException("The taxonomy has no default behaviour profile (migration 0013).");
        attributesByCategory = rows.Attributes.OrderBy(attribute => attribute.Key)
            .ToLookup(attribute => attribute.CategoryId);
    }

    public static TaxonomySnapshot Build(TaxonomyRows rows, double misspellingThreshold) =>
        new(rows, misspellingThreshold);

    public CategoryEntry? Find(Guid id) => visible.GetValueOrDefault(id);

    /// <summary>Visible children of a category, or the visible root categories for null, in admin order.</summary>
    public IReadOnlyList<CategoryEntry> ChildrenOf(Guid? parentId) => childrenByParent[parentId].ToList();

    public IReadOnlyList<CategoryEntry> RootsOf(string cluster) =>
        childrenByParent[null].Where(entry => entry.Row.Cluster == cluster).ToList();

    public bool HasChildren(Guid id) => childrenByParent.Contains(id);

    /// <summary>Active clusters with at least one visible category, in admin order (SCR-MC-12).</summary>
    public IReadOnlyList<ClusterRow> ClustersInUse() =>
        clustersByCode.Values.Where(cluster => clusterCodesInUse.Contains(cluster.Code))
            .OrderBy(cluster => cluster.SortOrder).ThenBy(cluster => cluster.Code, StringComparer.Ordinal).ToList();

    public ClusterRow? Cluster(string? code) => code is null ? null : clustersByCode.GetValueOrDefault(code);

    /// <summary>
    /// Search within categories (SCR-MC-12): any depth, English and Kannada names and every alias, strongest match
    /// first, then admin order.
    /// </summary>
    public IReadOnlyList<CategoryEntry> Search(string query, string? cluster, int limit)
    {
        var searched = SearchableText.Of(query);
        return visible.Values
            .Where(entry => cluster is null || entry.Row.Cluster == cluster)
            .Select(entry => (Entry: entry, Match: BestMatch(searched, entry)))
            .Where(candidate => candidate.Match.Strength != MatchStrength.None)
            .OrderByDescending(candidate => candidate.Match)
            .ThenBy(candidate => candidate.Entry.Row.SortOrder).ThenBy(candidate => candidate.Entry.Row.Slug)
            .Take(limit).Select(candidate => candidate.Entry).ToList();
    }

    /// <summary>The ancestors of a category, root first (a breadcrumb).</summary>
    public IReadOnlyList<CategoryEntry> AncestorsOf(CategoryEntry category)
    {
        var ancestors = new List<CategoryEntry>();
        for (var parentId = category.Row.ParentId; parentId is { } id; parentId = visible[id].Row.ParentId)
            ancestors.Insert(0, visible[id]);
        return ancestors;
    }

    /// <summary>
    /// 08 §1.6: each field comes from the category, else its nearest ancestor that sets it, else (restricted only)
    /// its cluster, else the platform default.
    /// </summary>
    public CategoryProfile ProfileOf(CategoryEntry category)
    {
        var chain = AncestorsOf(category).Append(category).Reverse()
            .Select(entry => profilesByCategory.GetValueOrDefault(entry.Id)).OfType<ProfileRow>().ToList();
        T Pick<T>(Func<ProfileRow, T?> field) where T : class =>
            chain.Select(field).FirstOrDefault(value => value is not null) ?? field(defaultProfile)!;
        bool PickFlag(Func<ProfileRow, bool?> field, bool? clusterValue = null) =>
            chain.Select(field).FirstOrDefault(value => value.HasValue) ?? clusterValue ?? field(defaultProfile)!.Value;

        var credential = Pick(profile => profile.RequiredCredential);
        return new CategoryProfile(
            Pick(profile => profile.TypicalLocationType),
            Pick(profile => profile.AllowedLocationTypes),
            Pick(profile => profile.AllowedPriceTypes),
            credential == NoCredential ? null : credential,
            PickFlag(profile => profile.IsStockTracked),
            PickFlag(profile => profile.IsRestricted, Cluster(category.Row.Cluster)?.IsRestricted),
            PickFlag(profile => profile.IsDirectoryOnly),
            PickFlag(profile => profile.AreReviewsEnabled),
            Pick(profile => profile.ReviewDimensions),
            PickFlag(profile => profile.ArePromotionsAllowed));
    }

    /// <summary>
    /// The attributes a category's offers can carry: its own and its ancestors'. A definition with the same key
    /// lower in the tree replaces the one above it (08 §1.6).
    /// </summary>
    public IReadOnlyList<AttributeRow> AttributesOf(CategoryEntry category) =>
        // Root first, so GroupBy keeps the order keys first appear in and Last() is the deepest definition.
        AncestorsOf(category).Append(category)
            .SelectMany(entry => attributesByCategory[entry.Id])
            .GroupBy(attribute => attribute.Key, StringComparer.Ordinal)
            .Select(definitions => definitions.Last())
            .ToList();

    private TextMatchResult BestMatch(SearchableText query, CategoryEntry entry) =>
        entry.SearchTexts.Select(text => TextMatch.Compare(query, text, misspellingThreshold)).Max();

    private bool IsVisible(CategoryRow category, IReadOnlyDictionary<Guid, CategoryRow> allCategories)
    {
        if (!category.IsActive || category.Cluster is { } code && !clustersByCode[code].IsActive) return false;
        if (category.ParentId is not { } parentId) return true;
        // A parent without an English name is not loaded (TaxonomyStore), so its children stay hidden too.
        return allCategories.TryGetValue(parentId, out var parent) && IsVisible(parent, allCategories);
    }

    private static IReadOnlyList<SearchableText> SearchTextsOf(CategoryRow category, IEnumerable<string> aliases) =>
        new[] { category.NameEn, category.NameKn }.OfType<string>().Concat(aliases)
            .Select(SearchableText.Of).ToList();
}
