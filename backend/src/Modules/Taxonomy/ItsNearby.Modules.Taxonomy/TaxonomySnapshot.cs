using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>A visible category and the names and aliases it can be found by.</summary>
public sealed record CategoryEntry(CategoryRow Row, IReadOnlyList<SearchableText> SearchTexts)
{
    public Guid Id => Row.Id;
}

/// <summary>
/// The whole taxonomy in memory (ARC-01.4, DEC-010), with the locality gazetteer for locality search (ST-024). Only
/// visible categories are reachable: a category is visible when it, every ancestor and its cluster are active.
/// Immutable, so requests share it without locks.
/// </summary>
public sealed class TaxonomySnapshot
{
    /// <summary>The stored marker for "no credential needed" (migration 0013); the API shows it as null.</summary>
    public const string NoCredential = "NONE";

    /// <summary>08 §1.3: categories are at most 4 levels below a root category (depth 0–4).</summary>
    public const int MaxDepth = 4;

    private readonly Dictionary<Guid, CategoryEntry> visible;
    private readonly Dictionary<string, CategoryEntry> visibleBySlug;
    private readonly ILookup<Guid?, CategoryEntry> childrenByParent;
    private readonly Dictionary<string, ClusterRow> clustersByCode;
    private readonly HashSet<string> clusterCodesInUse;
    private readonly Dictionary<Guid, ProfileRow> profilesByCategory;
    private readonly ProfileDefaults defaultProfile;
    private readonly ILookup<Guid, AttributeRow> attributesByCategory;
    private readonly Dictionary<(Guid CategoryId, string Field), TimeSpan> freshnessWindows;
    private readonly CategoryFreshness defaultFreshness;
    private readonly double misspellingThreshold;

    private TaxonomySnapshot(TaxonomyRows rows, double misspellingThreshold)
    {
        this.misspellingThreshold = misspellingThreshold;
        clustersByCode = rows.Clusters.ToDictionary(cluster => cluster.Code);
        var aliasesByCategory = rows.Aliases.ToLookup(alias => alias.CategoryId);
        var allCategories = rows.Categories.ToDictionary(category => category.Id);
        visible = rows.Categories
            .Where(category => IsVisible(category, allCategories))
            .Select(category => new CategoryEntry(category,
                SearchTextsOf(category, aliasesByCategory[category.Id].Select(alias => alias.Alias))))
            .ToDictionary(entry => entry.Id);
        // Slugs are citext and unique in the table (03 §3.3), so a lookup ignores case as the database would.
        visibleBySlug = visible.Values.ToDictionary(entry => entry.Row.Slug, StringComparer.OrdinalIgnoreCase);
        childrenByParent = visible.Values.OrderBy(entry => entry.Row.SortOrder)
            .ThenBy(entry => entry.Row.Slug, StringComparer.Ordinal).ToLookup(entry => entry.Row.ParentId);
        clusterCodesInUse = visible.Values.Select(entry => entry.Row.Cluster).OfType<string>().ToHashSet();
        profilesByCategory = rows.Profiles.Where(profile => profile.CategoryId.HasValue)
            .ToDictionary(profile => profile.CategoryId.GetValueOrDefault());
        defaultProfile = CompleteDefault(rows.Profiles.SingleOrDefault(profile => profile.CategoryId is null)
            ?? throw new InvalidOperationException("The taxonomy has no default behaviour profile (migration 0013)."));
        attributesByCategory = rows.Attributes.OrderBy(attribute => attribute.Key, StringComparer.Ordinal)
            .ToLookup(attribute => attribute.CategoryId);
        freshnessWindows = rows.FreshnessPolicies.Where(policy => policy.CategoryId.HasValue)
            .ToDictionary(policy => (policy.CategoryId.GetValueOrDefault(), policy.Field), policy => policy.FreshFor);
        defaultFreshness = DefaultFreshness(rows.FreshnessPolicies.Where(policy => policy.CategoryId is null));
        Localities = new LocalityIndex(rows.Localities, misspellingThreshold);
        SearchVocabulary = SearchVocabularyBuilder.Build(visible.Values, aliasesByCategory, rows,
            new SearchVocabularyBuilder.InheritedFacts(FreshnessOf, AttributesOf), defaultFreshness);
    }

    /// <summary>Locality search (API-20.7).</summary>
    public LocalityIndex Localities { get; }

    /// <summary>The words Search's query understanding needs (ST-031), built once per snapshot.</summary>
    public SearchVocabulary SearchVocabulary { get; }

    public static TaxonomySnapshot Build(TaxonomyRows rows, double misspellingThreshold) =>
        new(rows, misspellingThreshold);

    public CategoryEntry? Find(Guid id) => visible.GetValueOrDefault(id);

    /// <summary>A visible category by its slug (ST-042's category pages), else null.</summary>
    public CategoryEntry? FindBySlug(string slug) => visibleBySlug.GetValueOrDefault(slug);

    /// <summary>Visible children of a category, or the visible root categories for null, in admin order.</summary>
    public IReadOnlyList<CategoryEntry> ChildrenOf(Guid? parentId) => childrenByParent[parentId].ToList();

    public IReadOnlyList<CategoryEntry> RootsOf(string cluster) =>
        childrenByParent[null].Where(entry => entry.Row.Cluster == cluster).ToList();

    public bool HasChildren(Guid id) => childrenByParent.Contains(id);

    /// <summary>Active clusters with at least one visible category, in admin order (SCR-MC-12).</summary>
    public IReadOnlyList<ClusterRow> ClustersInUse() =>
        clustersByCode.Values.Where(cluster => clusterCodesInUse.Contains(cluster.Code))
            .OrderBy(cluster => cluster.SortOrder).ThenBy(cluster => cluster.Code, StringComparer.Ordinal).ToList();

    /// <summary>
    /// DEC-011: the home's cluster shortcuts in rank order. Only clusters with a visible category, so the home
    /// never offers an empty shortcut (08 §4 G-4).
    /// </summary>
    public IReadOnlyList<ClusterRow> HomeShortcuts() =>
        clustersByCode.Values
            .Where(cluster => cluster.HomeShortcutRank.HasValue && clusterCodesInUse.Contains(cluster.Code))
            .OrderBy(cluster => cluster.HomeShortcutRank).ThenBy(cluster => cluster.Code, StringComparer.Ordinal)
            .ToList();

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
            .ThenBy(candidate => candidate.Entry.Row.SortOrder)
            .ThenBy(candidate => candidate.Entry.Row.Slug, StringComparer.Ordinal)
            .Take(limit).Select(candidate => candidate.Entry).ToList();
    }

    /// <summary>The ancestors of a category, root first (a breadcrumb).</summary>
    public IReadOnlyList<CategoryEntry> AncestorsOf(CategoryEntry category)
    {
        var ancestors = new List<CategoryEntry>();
        for (var parentId = category.Row.ParentId; parentId is { } id; parentId = visible[id].Row.ParentId)
        {
            ancestors.Insert(0, visible[id]);
        }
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
        T Pick<T>(Func<ProfileRow, T?> stored, T fallback) where T : class =>
            chain.Select(stored).FirstOrDefault(value => value is not null) ?? fallback;
        bool PickFlag(Func<ProfileRow, bool?> stored, bool fallback) =>
            chain.Select(stored).FirstOrDefault(value => value.HasValue) ?? fallback;

        var fallback = defaultProfile;
        var credential = Pick(profile => profile.RequiredCredential, fallback.RequiredCredential);
        return new CategoryProfile(
            Pick(profile => profile.TypicalLocationType, fallback.TypicalLocationType),
            Pick(profile => profile.AllowedLocationTypes, fallback.AllowedLocationTypes),
            Pick(profile => profile.AllowedPriceTypes, fallback.AllowedPriceTypes),
            credential == NoCredential ? null : credential,
            PickFlag(profile => profile.IsStockTracked, fallback.IsStockTracked),
            PickFlag(profile => profile.IsRestricted,
                Cluster(category.Row.Cluster)?.IsRestricted ?? fallback.IsRestricted),
            PickFlag(profile => profile.IsDirectoryOnly, fallback.IsDirectoryOnly),
            PickFlag(profile => profile.AreReviewsEnabled, fallback.AreReviewsEnabled),
            Pick(profile => profile.ReviewDimensions, fallback.ReviewDimensions),
            PickFlag(profile => profile.ArePromotionsAllowed, fallback.ArePromotionsAllowed),
            PickFlag(profile => profile.AreBatchesAllowed, fallback.AreBatchesAllowed),
            PickFlag(profile => profile.IsClosedToBusinesses, fallback.IsClosedToBusinesses));
    }

    /// <summary>
    /// 01 §5.4 ("admin-configurable per category, inherit from parent"): each field's freshness window comes from the
    /// category, else its nearest ancestor that sets it, else the platform default.
    /// </summary>
    public CategoryFreshness FreshnessOf(CategoryEntry category)
    {
        var nearestFirst = AncestorsOf(category).Append(category).Reverse().Select(entry => entry.Id).ToList();
        TimeSpan Pick(string field, TimeSpan fallback) =>
            nearestFirst.Select(id =>
                    freshnessWindows.TryGetValue((id, field), out var window) ? window : (TimeSpan?)null)
                .FirstOrDefault(window => window.HasValue) ?? fallback;

        return new CategoryFreshness(
            Pick(FreshnessFields.Price, defaultFreshness.PriceFreshFor),
            Pick(FreshnessFields.Stock, defaultFreshness.StockFreshFor),
            Pick(FreshnessFields.ServiceDetails, defaultFreshness.ServiceDetailsFreshFor))
        {
            AvailabilityFreshFor = Pick(FreshnessFields.Availability, defaultFreshness.AvailabilityFreshFor)
        };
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

    /// <summary>
    /// Walks up at most <see cref="MaxDepth"/> parents: a parent loop or a deeper tree fails the load loudly instead
    /// of overflowing the stack and taking the API down.
    /// </summary>
    private bool IsVisible(CategoryRow category, IReadOnlyDictionary<Guid, CategoryRow> allCategories)
    {
        var current = category;
        for (var level = 0; level <= MaxDepth; level++)
        {
            if (!current.IsActive || current.Cluster is { } code && !clustersByCode[code].IsActive) return false;
            if (current.ParentId is not { } parentId) return true;
            // A parent without an English name is not loaded (TaxonomyStore), so its children stay hidden too.
            if (!allCategories.TryGetValue(parentId, out var parent)) return false;
            current = parent;
        }
        throw new InvalidOperationException(
            $"Category {category.Id} is more than {MaxDepth} levels deep or in a parent loop (08 §1.3).");
    }

    /// <summary>
    /// The platform default must set every field (ck_category_profiles_default_complete). Checked once at load,
    /// so a broken default fails the load instead of every category request.
    /// </summary>
    private static ProfileDefaults CompleteDefault(ProfileRow row) => new(
        row.TypicalLocationType ?? throw Incomplete(nameof(row.TypicalLocationType)),
        row.AllowedLocationTypes ?? throw Incomplete(nameof(row.AllowedLocationTypes)),
        row.AllowedPriceTypes ?? throw Incomplete(nameof(row.AllowedPriceTypes)),
        row.RequiredCredential ?? throw Incomplete(nameof(row.RequiredCredential)),
        row.IsStockTracked ?? throw Incomplete(nameof(row.IsStockTracked)),
        row.IsRestricted ?? throw Incomplete(nameof(row.IsRestricted)),
        row.IsDirectoryOnly ?? throw Incomplete(nameof(row.IsDirectoryOnly)),
        row.AreReviewsEnabled ?? throw Incomplete(nameof(row.AreReviewsEnabled)),
        row.ReviewDimensions ?? throw Incomplete(nameof(row.ReviewDimensions)),
        row.ArePromotionsAllowed ?? throw Incomplete(nameof(row.ArePromotionsAllowed)),
        row.AreBatchesAllowed ?? throw Incomplete(nameof(row.AreBatchesAllowed)),
        row.IsClosedToBusinesses ?? throw Incomplete(nameof(row.IsClosedToBusinesses)));

    private static InvalidOperationException Incomplete(string field) =>
        new($"The default behaviour profile has no {field} (migration 0013).");

    /// <summary>
    /// The platform default must set every field's window (0004, 0071). Checked once at load, so a missing default
    /// fails the load instead of every search.
    /// </summary>
    private static CategoryFreshness DefaultFreshness(IEnumerable<FreshnessRow> defaults)
    {
        var windows = defaults.ToDictionary(policy => policy.Field, policy => policy.FreshFor);
        TimeSpan Window(string field) => windows.TryGetValue(field, out var window)
            ? window
            : throw new InvalidOperationException(
                $"The taxonomy has no default {field} freshness window (migrations 0004 and 0071).");

        return new CategoryFreshness(Window(FreshnessFields.Price), Window(FreshnessFields.Stock),
            Window(FreshnessFields.ServiceDetails))
        {
            AvailabilityFreshFor = Window(FreshnessFields.Availability)
        };
    }

    /// <summary>The platform default with every field set: what a category falls back to.</summary>
    private sealed record ProfileDefaults(
        string TypicalLocationType,
        string[] AllowedLocationTypes,
        string[] AllowedPriceTypes,
        string RequiredCredential,
        bool IsStockTracked,
        bool IsRestricted,
        bool IsDirectoryOnly,
        bool AreReviewsEnabled,
        string[] ReviewDimensions,
        bool ArePromotionsAllowed,
        bool AreBatchesAllowed,
        bool IsClosedToBusinesses);

    private static IReadOnlyList<SearchableText> SearchTextsOf(CategoryRow category, IEnumerable<string> aliases) =>
        new[] { category.NameEn, category.NameKn }.OfType<string>().Concat(aliases)
            .Select(SearchableText.Of).ToList();
}
