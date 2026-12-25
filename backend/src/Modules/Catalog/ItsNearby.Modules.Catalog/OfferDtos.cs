using System.Text.Json;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// What a provider answer's freshness is computed with: the rules, the moment, and the business's state.
/// </summary>
public sealed record FreshnessContext(CategoryRuleBook Rules, DateTimeOffset Now, bool IsManaged)
{
    /// <summary>When the business last changed hands (S-9); null when it never did.</summary>
    public DateTimeOffset? ManagementChangedAt { get; init; }

    /// <summary>
    /// Whether a confirmation made then still speaks for the business: someone manages it, and it hasn't changed hands
    /// since. What customers are shown follows the same rule (<see cref="PublicOfferCards"/>).
    /// </summary>
    public bool Counts(DateTimeOffset? confirmedAt) =>
        IsManaged && !(ManagementChangedAt is { } changedAt && confirmedAt <= changedAt);

    /// <summary>
    /// Provider answers treat only an UNMANAGED business as "not managed" (design §23.7): a draft's NEVER_MANAGED
    /// business reads its own confirmations.
    /// </summary>
    public static FreshnessContext Of(CategoryRuleBook rules, DateTimeOffset now, CatalogBranch branch) =>
        new(rules, now, branch.BusinessManagementStatus != BusinessStates.Unmanaged)
        {
            ManagementChangedAt = branch.ManagementChangedAt
        };
}

/// <summary>
/// <see cref="ProviderOfferDto"/> from a row (design §9.2). Freshness is computed now, by the one rule
/// (<see cref="OfferFreshness"/>), with the windows of the item's category (the platform's when the category is no
/// longer visible), in the provider's five states. Stock only for a stock-tracked product, service details only for a
/// service.
/// </summary>
public static class OfferDtos
{
    public const string Currency = "INR";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static ProviderOfferDto From(OfferRow row, FreshnessContext context)
    {
        var rules = context.Rules.Find(row.Item.CategoryId);
        var windows = rules?.Freshness ?? context.Rules.DefaultFreshness;
        var validUntil = Utc(row.ValidUntil);
        string FreshnessOf(DateTime? confirmedAt, TimeSpan window) => OfferFreshness.LabelOf(OfferFreshness.StateOf(
            new FreshnessFact(Utc(confirmedAt), window, context.Counts(Utc(confirmedAt)), ValidUntil: validUntil),
            context.Now));
        var isService = row.Item.Kind == ItemKinds.Service;
        var tracksStock = !isService && (rules?.IsStockTracked == true || row.StockStatus is not null);
        return new ProviderOfferDto(row.Id, row.BranchId, row.BusinessId, row.Item.Id, row.Item.Kind,
            row.Item.CategoryId, row.TitleOverride ?? row.Item.CanonicalName,
            row.TitleOverrideKn ?? row.Item.CanonicalNameKn, row.TitleOverride, row.TitleOverrideKn, row.Item.Brand,
            row.Item.Model, row.Item.Gtin, AttributesOf(row), row.Description, row.DescriptionKn, row.Sku, row.Status,
            new OfferPriceDto(row.Price.Type!, row.Price.Amount, row.Price.MaxAmount, row.Price.Unit, row.Price.UnitKn,
                row.Price.MinHours, row.Price.Mrp, Currency, Utc(row.PriceConfirmedAt),
                FreshnessOf(row.PriceConfirmedAt, windows.PriceFreshFor)),
            tracksStock
                ? new OfferStockDto(row.StockStatus, row.StockQuantity, Utc(row.StockConfirmedAt),
                    FreshnessOf(row.StockConfirmedAt, windows.StockFreshFor))
                : null,
            isService
                ? new OfferServiceDetailsDto(Utc(row.ServiceDetailsConfirmedAt),
                    FreshnessOf(row.ServiceDetailsConfirmedAt, windows.ServiceDetailsFreshFor))
                : null,
            JsonSerializer.Deserialize<List<OfferBatchDto>>(row.Batches, Json)!, validUntil, Utc(row.PublishedAt),
            row.Version, Utc(row.CreatedAt), Utc(row.UpdatedAt))
        {
            Availability = RentalRules.IsRental(rules)
                ? RentalAvailability.StateOf(new RentalFact(row.RentalStatus, row.RentalAvailableFrom,
                    context.Counts(Utc(row.RentalConfirmedAt)) ? Utc(row.RentalConfirmedAt) : null),
                    windows.AvailabilityFreshFor, context.Now)
                : null
        };
    }

    /// <summary>
    /// The item's identity attributes and the offer's own, as one map (§9.4); the keys never overlap.
    /// </summary>
    private static IReadOnlyDictionary<string, object?> AttributesOf(OfferRow row)
    {
        var merged = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var source in new[] { row.Item.Attributes, row.Attributes })
        {
            using var document = JsonDocument.Parse(source);
            foreach (var property in document.RootElement.EnumerateObject())
                merged[property.Name] = property.Value.Clone();
        }
        return merged;
    }

    private static DateTimeOffset Utc(DateTime timestamp) =>
        new(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc), TimeSpan.Zero);

    private static DateTimeOffset? Utc(DateTime? timestamp) => timestamp is { } value ? Utc(value) : null;
}
