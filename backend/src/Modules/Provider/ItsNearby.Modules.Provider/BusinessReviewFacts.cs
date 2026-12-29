namespace ItsNearby.Modules.Provider;

/// <summary>
/// What the staff lists of a business's waiting name and waiting link show of the business besides: public facts only
/// (security review ST-053 S-12, §22.2). Properties, not a constructor: Dapper reports an array column as
/// System.Array, which matches no constructor.
/// </summary>
internal abstract record BusinessReviewFacts
{
    /// <summary>
    /// The columns, over <c>provider.businesses business</c>; reads <c>@published</c>. The localities are its published
    /// shops', by name (LOC-05 leaves service-area-only branches out). A business has at most 50 branches, so the
    /// arrays are small.
    /// </summary>
    public const string Columns = """
        (SELECT count(*) FROM provider.branches branch
         WHERE branch.business_id = business.id AND branch.archived_at IS NULL)::int AS branchCount,
        ARRAY(SELECT category.category_id FROM provider.business_categories category
              WHERE category.business_id = business.id
              ORDER BY category.is_primary DESC, category.category_id) AS categoryIds,
        ARRAY(SELECT DISTINCT locality.name_en FROM provider.branches branch
              JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
              WHERE branch.business_id = business.id AND branch.status = @published
                AND branch.location_type <> 'SERVICE_AREA_ONLY'
              ORDER BY locality.name_en) AS localities
        """;

    public int BranchCount { get; init; }
    public Guid[] CategoryIds { get; init; } = [];
    public string[] Localities { get; init; } = [];

    /// <summary>A category the vocabulary doesn't show (made inactive) is left out: customers don't see it.</summary>
    protected List<string> CategoriesOf(IReadOnlyDictionary<Guid, string> names) =>
        CategoryIds.Where(names.ContainsKey).Select(id => names[id]).ToList();
}
