using System.Text.Json.Serialization;

namespace ItsNearby.Modules.Catalog.Contracts;

/// <summary>
/// The public cards of offers (ST-060 design §12): API-21.1's <c>offersPreview</c>, read by Provider's profile, and
/// the item of a report, read by Trust for staff (BUG-055), through this contract (ARC-02.1). So Catalog builds every
/// public offer answer, and the others only place it.
/// </summary>
public interface IOfferCardSource
{
    /// <summary>
    /// Up to <see cref="PreviewSize"/> cards of the branch's public offers, newest confirmation first; none for a
    /// branch that isn't public or has no public offer.
    /// </summary>
    Task<IReadOnlyList<OfferCard>> PreviewAsync(Guid branchId, string locale, CancellationToken ct);

    /// <summary>The offer as customers see it now; null when they can't.</summary>
    Task<OfferCard?> CardAsync(Guid offerId, string locale, CancellationToken ct);

    /// <summary>§12: the profile shows up to 10 offers.</summary>
    const int PreviewSize = 10;
}

/// <summary>
/// <c>OfferCard</c> (API-21.2, API-01.5; design §12), an allowlist with a contract test listing its fields
/// (ARC-02.5): never a SKU, a stock quantity, an actor or any location (LOC-05). Title and unit in the request's
/// language. <see cref="Stock"/> only for a product of a MANAGED business (V2-LIF-03.1). Freshness in the public
/// vocabulary, computed at read time by search's rule (INV-06). <see cref="Images"/> stays empty until the media
/// story.
/// </summary>
public sealed record OfferCard(
    Guid Id,
    string Title,
    Guid CategoryId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Brand,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model,
    OfferCardPrice Price,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OfferCardStock? Stock,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ValidUntil,
    IReadOnlyList<object> Images)
{
    /// <summary>
    /// The words of its page's address (<see cref="OfferSlug"/>), the same in both languages; absent when the English
    /// title gives none, and the address is then the id alone.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Slug { get; init; }

    /// <summary>Whether a rental can be had now (ST-111, ST-112); absent outside the rental categories.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RentalAvailabilityDto? Availability { get; init; }

    /// <summary>Who can stay and what is included, of a room (ST-114); absent outside the stays.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StayDto? Stay { get; init; }
}

/// <summary>
/// A card's price (01 §5.2): a QUOTE has no amount, range, unit or minimum hours (AC-CAT-02).
/// <see cref="ConfirmedAt"/> is null when never confirmed, or confirmed at or before the business's last management
/// change (S-9).
/// </summary>
public sealed record OfferCardPrice(
    string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MaxAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MinHours,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    string Freshness);

/// <summary>A product's stock as customers see it: a status and its freshness, never the provider's quantity.</summary>
public sealed record OfferCardStock(string Status, DateTimeOffset? ConfirmedAt, string Freshness);
