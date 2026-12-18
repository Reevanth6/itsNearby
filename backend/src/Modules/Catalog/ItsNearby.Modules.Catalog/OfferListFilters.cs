using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>The business states an offer write reads (03 §3.2; S-14), as Provider's contract reports them.</summary>
public static class BusinessStates
{
    public const string Verified = "VERIFIED";
    public const string Managed = "MANAGED";
    public const string Unmanaged = "UNMANAGED";
}

/// <summary>
/// API-50.3's query: <c>status</c>, <c>freshness</c>, <c>q</c>, <c>cursor</c>, <c>limit</c> (design §9.2).
/// </summary>
public sealed record OfferListFilter(string? Status, string? Freshness, string? Query, string? Cursor, int? Limit);

/// <summary>
/// The checks of a list's filters and of a body's shape, and the windows of the freshness filter (design §9.2).
/// </summary>
public static class OfferListFilters
{
    private static readonly string[] FreshnessFilters =
        [OfferFreshnessFilters.StalePrice, OfferFreshnessFilters.StaleStock];

    public static List<FieldError> Check(OfferListFilter filter, int maxQueryLength)
    {
        var check = new List<FieldError>();
        if (filter.Status is { } status && !OfferStatuses.Listable.Contains(status))
            check.Add(new FieldError("status", FieldCodes.Invalid, "Not a status an offer can be listed in."));
        if (filter.Freshness is { } freshness && !FreshnessFilters.Contains(freshness))
            check.Add(new FieldError("freshness", FieldCodes.Invalid, "Use STALE_PRICE or STALE_STOCK."));
        if (filter.Query is { } query && (query.Trim().Length == 0 || query.Length > maxQueryLength))
            check.Add(new FieldError("q", FieldCodes.Invalid, $"Search with 1 to {maxQueryLength} characters."));
        return check;
    }

    /// <summary>
    /// <c>q</c> as an ILIKE "contains" pattern: <c>\</c>, <c>%</c> and <c>_</c> are escaped (S-11, A-17), so a
    /// <c>%</c> matches only a percent sign.
    /// </summary>
    public static string ContainsPattern(string query) =>
        "%" + query.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";

    /// <summary>
    /// The windows the SQL freshness filter compares against (C-7): for each of the branch's categories, its price and
    /// stock windows and whether it tracks stock, as <see cref="OfferDtos"/> reads them (the default windows and no
    /// stock tracking for a category that is no longer visible).
    /// </summary>
    public static CategoryWindows WindowsOf(IReadOnlyList<Guid> categoryIds, CategoryRuleBook book)
    {
        var rules = categoryIds.Select(book.Find).ToList();
        var windows = rules.Select(rule => rule?.Freshness ?? book.DefaultFreshness).ToList();
        return new CategoryWindows([.. categoryIds], [.. windows.Select(window => window.PriceFreshFor)],
            [.. windows.Select(window => window.StockFreshFor)],
            [.. rules.Select(rule => rule?.IsStockTracked == true)], book.DefaultFreshness.PriceFreshFor,
            book.DefaultFreshness.StockFreshFor);
    }

    /// <summary>
    /// The body's shape (design §9.1): a create names its branch and exactly one of <c>catalogItemId</c> and
    /// <c>newItem</c>; a PATCH names at most one of the two.
    /// </summary>
    public static void CheckShape(OfferInput input, bool isCreate, FieldCheck check)
    {
        var namesItem = input.CatalogItemId.Value is not null;
        var hasNewItem = input.NewItem is not null;
        if (namesItem && hasNewItem) check.Fail("newItem", FieldCodes.OnlyOne);
        if (!isCreate) return;
        if (input.BranchId.Value is null) check.Fail("branchId", FieldCodes.Required);
        if (!namesItem && !hasNewItem) check.Fail("catalogItemId", FieldCodes.Required);
    }
}
