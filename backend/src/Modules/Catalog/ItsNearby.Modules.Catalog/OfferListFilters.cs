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
/// The checks of a list's filters and of a body's shape, and the freshness filter itself (design §9.2).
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
    /// STALE_PRICE: the price isn't FRESH (AGING, STALE, UNKNOWN or EXPIRED); STALE_STOCK: a product's tracked stock
    /// isn't FRESH. What the provider should reconfirm.
    /// </summary>
    public static bool Matches(ProviderOfferDto offer, string? freshness) => freshness switch
    {
        OfferFreshnessFilters.StalePrice => offer.Price.Freshness != Taxonomy.Contracts.OfferFreshness.FreshLabel,
        OfferFreshnessFilters.StaleStock => offer.Stock is { } stock
                                            && stock.Freshness != Taxonomy.Contracts.OfferFreshness.FreshLabel,
        _ => true
    };

    /// <summary>
    /// The body's shape (design §9.1): a create names its branch and exactly one of <c>catalogItemId</c> and
    /// <c>newItem</c>, and can't publish yet (slice 2); a PATCH names at most one of the two.
    /// </summary>
    public static void CheckShape(OfferInput input, bool isCreate, FieldCheck check)
    {
        var namesItem = input.CatalogItemId.Value is not null;
        var hasNewItem = input.NewItem is not null;
        if (namesItem && hasNewItem) check.Fail("newItem", FieldCodes.OnlyOne);
        if (!isCreate) return;
        if (input.BranchId.Value is null) check.Fail("branchId", FieldCodes.Required);
        if (!namesItem && !hasNewItem) check.Fail("catalogItemId", FieldCodes.Required);
        if (input.Publish) check.Fail("publish", FieldCodes.NotAvailable);
    }
}
