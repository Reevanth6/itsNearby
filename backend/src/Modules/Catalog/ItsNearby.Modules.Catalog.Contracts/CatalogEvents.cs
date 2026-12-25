namespace ItsNearby.Modules.Catalog.Contracts;

/// <summary>Public contract of the Catalog module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class CatalogEvents
{
    public const string Module = "Catalog";

    /// <summary>
    /// What a public offer shows changed, or it became public or stopped being public (EVT-15, ST-060 design §13.1):
    /// written in the transaction of every write to an offer that is PUBLISHED before or after it, the expiry job's
    /// included. Search's offer documents follow it (slice 3). A draft's writes send nothing.
    /// </summary>
    public const string OfferingChanged = "OfferingChanged";
}

/// <summary>
/// OfferingChanged (EVT-15): ids, what changed (<see cref="OfferChangedFields"/>), the offer's status after the write
/// and its new <c>version</c>, so a consumer can ignore an event older than what it already has. Never a value, a
/// SKU, a stock quantity or a location (design §13.1, §18; ARC-09.1).
/// </summary>
public sealed record OfferingChangedPayload(Guid OfferId, Guid BranchId, Guid BusinessId, Guid CatalogItemId,
    string Status, IReadOnlyList<string> ChangedFields, int SourceVersion);

/// <summary>The names <see cref="OfferingChangedPayload.ChangedFields"/> uses: public fields only (§13.1).</summary>
public static class OfferChangedFields
{
    public const string Status = "status";
    public const string Title = "title";
    public const string Price = "price";
    public const string Stock = "stock";
    public const string ServiceDetails = "serviceDetails";
    public const string Availability = "availability";
    public const string Validity = "validity";
    public const string Description = "description";
    public const string Attributes = "attributes";
    public const string Batches = "batches";
    public const string Category = "category";
}
