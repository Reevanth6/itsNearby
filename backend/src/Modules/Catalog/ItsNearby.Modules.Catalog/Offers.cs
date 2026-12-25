using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>The <c>offers.status</c> values (03 §3.4, SM-05).</summary>
public static class OfferStatuses
{
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string Paused = "PAUSED";
    public const string Expired = "EXPIRED";
    public const string Removed = "REMOVED";
    public const string Suspended = "SUSPENDED";

    /// <summary>What the list's <c>status</c> filter may name; REMOVED offers are never listed (design §9.2).</summary>
    public static readonly string[] Listable = [Draft, Published, Paused, Expired, Suspended];
}

/// <summary>The <c>offers.price_type</c> values (CAT-02, 01 §5.2).</summary>
public static class PriceTypes
{
    public const string Fixed = "FIXED";
    public const string StartingAt = "STARTING_AT";
    public const string Hourly = "HOURLY";
    public const string Quote = "QUOTE";

    public static readonly string[] All = [Fixed, StartingAt, Hourly, Quote];

    /// <summary>01 §5.2: a product takes FIXED, QUOTE or STARTING_AT; HOURLY is for services only.</summary>
    public static readonly string[] ForProducts = [Fixed, StartingAt, Quote];
}

/// <summary>The <c>offers.stock_status</c> values (01 §5.3).</summary>
public static class StockStatuses
{
    public const string Unknown = "UNKNOWN";

    public static readonly string[] All = ["IN_STOCK", "LOW_STOCK", "OUT_OF_STOCK", "ON_ORDER", Unknown];
}

/// <summary>The <c>catalog_items.kind</c> values (03 §3.4); a category's MIXED takes either.</summary>
public static class ItemKinds
{
    public const string Product = "PRODUCT";
    public const string Service = "SERVICE";
}

/// <summary>The <c>catalog_items.origin</c> and history <c>source</c> values this story writes.</summary>
public static class CatalogSources
{
    public const string ProviderOrigin = "PROVIDER";
    public const string Manual = "MANUAL";
}

/// <summary>
/// API-50.3 list filters on freshness (design §9.2; DEC-062): the price, the stock, or a service's details are not
/// FRESH.
/// </summary>
public static class OfferFreshnessFilters
{
    public const string StalePrice = "STALE_PRICE";
    public const string StaleStock = "STALE_STOCK";
    public const string StaleDetails = "STALE_DETAILS";

    /// <summary>A rental that isn't said to be available, unavailable or back later, as of now (ST-111).</summary>
    public const string StaleAvailability = "STALE_AVAILABILITY";

    public static readonly string[] All = [StalePrice, StaleStock, StaleDetails, StaleAvailability];
}

/// <summary>
/// <c>ProviderOfferDto</c> (design §9.2): the business's own view of an offer, SKU and stock quantity included, so it
/// is never cached (<c>Cache-Control: no-store</c>). Freshness in FRESH, AGING, STALE, UNKNOWN or EXPIRED (§7).
/// </summary>
public sealed record ProviderOfferDto(
    Guid Id,
    Guid BranchId,
    Guid BusinessId,
    Guid CatalogItemId,
    string Kind,
    Guid CategoryId,
    string Title,
    string? TitleKn,
    string? TitleOverride,
    string? TitleOverrideKn,
    string? Brand,
    string? Model,
    string? Gtin,
    IReadOnlyDictionary<string, object?> Attributes,
    string? Description,
    string? DescriptionKn,
    string? Sku,
    string Status,
    OfferPriceDto Price,
    OfferStockDto? Stock,
    OfferServiceDetailsDto? ServiceDetails,
    IReadOnlyList<OfferBatchDto> Batches,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? PublishedAt,
    int Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>In a rental category (ST-111), else null.</summary>
    public RentalAvailabilityDto? Availability { get; init; }
}

/// <summary>An offer's price as a provider sees it (§4); amounts are numbers (owner Q12).</summary>
public sealed record OfferPriceDto(
    string Type,
    decimal? Amount,
    decimal? MaxAmount,
    string? Unit,
    string? UnitKn,
    int? MinHours,
    decimal? Mrp,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    string Freshness);

/// <summary>Stock of a stock-tracked product (§5): the quantity is the provider's own note, never public.</summary>
public sealed record OfferStockDto(string? Status, int? Quantity, DateTimeOffset? ConfirmedAt, string Freshness);

/// <summary>When a service's details (description, attributes, batches) were last confirmed (§7).</summary>
public sealed record OfferServiceDetailsDto(DateTimeOffset? ConfirmedAt, string Freshness);

/// <summary>A class batch (08 G-3): information only, nothing to book (D001, INV-01).</summary>
public sealed record OfferBatchDto(
    IReadOnlyList<string> Days,
    string StartTime,
    string EndTime,
    string? AgeGroup,
    string? Level,
    string? Note);
