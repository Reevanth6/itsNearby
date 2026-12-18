using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>The price of an offer as it will be stored (design §4).</summary>
public sealed record OfferPrice(
    string? Type,
    decimal? Amount,
    decimal? MaxAmount,
    string? Unit,
    string? UnitKn,
    int? MinHours,
    decimal? Mrp);

/// <summary>An offer as it will be stored, after a create or a PATCH is merged onto what was there (§9.3).</summary>
public sealed record OfferFacts(
    string ItemKind,
    OfferPrice Price,
    string? StockStatus,
    int? StockQuantity,
    IReadOnlyList<OfferBatchDto> Batches);

/// <summary>
/// The rules that read more than one field, or the category, checked on the whole offer after merging (design §4–§6,
/// §11): a price is checked as a whole, so a PATCH that changes the type sends the type's fields with it.
/// </summary>
public static class OfferRules
{
    /// <summary>
    /// 08 §2 and §11: a category that is hidden, directory-only or restricted takes no offers (422, before any
    /// field is looked at); null when the category takes them.
    /// </summary>
    public static Error? CategoryRefusal(CategoryRules? rules) => rules switch
    {
        null => CatalogErrors.CategoryUnavailable,
        { IsDirectoryOnly: true } => CatalogErrors.DirectoryOnly,
        { IsRestricted: true } => CatalogErrors.Restricted,
        _ => null
    };

    /// <summary>
    /// The price type is in the category's allowed list (an empty list: no prices) and suits the kind: HOURLY is for
    /// services only (01 §5.2). 422 <c>price_type_not_allowed</c>.
    /// </summary>
    public static bool IsPriceTypeAllowed(string priceType, string itemKind, CategoryRules rules) =>
        rules.AllowedPriceTypes.Contains(priceType)
        && (itemKind == ItemKinds.Service || PriceTypes.ForProducts.Contains(priceType));

    /// <summary>The field rules of a whole offer; each failure is recorded on the check.</summary>
    public static void Check(OfferFacts offer, CategoryRules rules, FieldCheck check)
    {
        CheckPrice(offer.Price, offer.ItemKind, check);
        CheckStock(offer, rules, check);
        if (offer.Batches.Count > 0 && !(offer.ItemKind == ItemKinds.Service && rules.AreBatchesAllowed))
            check.Fail("batches", FieldCodes.BatchesNotAllowed);
    }

    private static void CheckPrice(OfferPrice price, string itemKind, FieldCheck check)
    {
        if (price.Type is null)
        {
            check.Fail("priceType", FieldCodes.Required);
            return;
        }
        if (price.Type == PriceTypes.Quote)
        {
            CheckQuote(price, check);
            return;
        }
        if (price.Amount is null) check.Fail("priceAmount", FieldCodes.RequiredForPriceType);
        if (price.MaxAmount is { } maximum)
        {
            if (price.Type != PriceTypes.StartingAt) check.Fail("priceMaxAmount", FieldCodes.RangeRequiresStartingAt);
            else if (price.Amount is { } amount && maximum <= amount)
                check.Fail("priceMaxAmount", FieldCodes.RangeNotAboveAmount);
        }
        // Owner Q3 (DEC-052 item 3): HOURLY is always per hour; a typed unit is a FIXED price with a unit. Elsewhere
        // the Kannada unit comes only with an English one (08 G-1).
        if (price.Type == PriceTypes.Hourly && (price.Unit is not null || price.UnitKn is not null))
            check.Fail("priceUnit", FieldCodes.UnitNotAllowed);
        else if (price.UnitKn is not null && price.Unit is null) check.Fail("priceUnit", FieldCodes.Required);
        if (price.MinHours is not null && price.Type != PriceTypes.Hourly)
            check.Fail("priceMinHours", FieldCodes.MinHoursHourlyOnly);
        CheckMrp(price, itemKind, check);
    }

    /// <summary>"Price on request": no number of any kind, no unit (AC-CAT-02).</summary>
    private static void CheckQuote(OfferPrice price, FieldCheck check)
    {
        if (price.Amount is not null) check.Fail("priceAmount", FieldCodes.PriceForbiddenForQuote);
        if (price.MaxAmount is not null) check.Fail("priceMaxAmount", FieldCodes.PriceForbiddenForQuote);
        if (price.Mrp is not null) check.Fail("mrpAmount", FieldCodes.PriceForbiddenForQuote);
        if (price.Unit is not null || price.UnitKn is not null) check.Fail("priceUnit", FieldCodes.UnitNotAllowed);
        if (price.MinHours is not null) check.Fail("priceMinHours", FieldCodes.MinHoursHourlyOnly);
    }

    /// <summary>01 §5.2: an MRP only for a product, never below the price.</summary>
    private static void CheckMrp(OfferPrice price, string itemKind, FieldCheck check)
    {
        if (price.Mrp is not { } mrp) return;
        if (itemKind != ItemKinds.Product) check.Fail("mrpAmount", FieldCodes.MrpProductsOnly);
        else if (price.Amount is { } amount && mrp < amount) check.Fail("mrpAmount", FieldCodes.MrpBelowAmount);
    }

    /// <summary>
    /// §5, §23.5: stock only on a product whose category tracks it; a service gets 03's
    /// <c>stock_not_applicable_to_service</c>, an untracked product <c>stock_not_tracked</c>. A quantity needs a
    /// status.
    /// </summary>
    private static void CheckStock(OfferFacts offer, CategoryRules rules, FieldCheck check)
    {
        if (offer.StockStatus is null && offer.StockQuantity is null) return;
        var field = offer.StockStatus is null ? "stockQuantity" : "stockStatus";
        if (offer.ItemKind == ItemKinds.Service) check.Fail(field, FieldCodes.StockNotApplicableToService);
        else if (!rules.IsStockTracked) check.Fail(field, FieldCodes.StockNotTracked);
        else if (offer.StockStatus is null) check.Fail("stockStatus", FieldCodes.Required);
    }
}
