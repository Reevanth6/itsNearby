using System.Text.Json.Serialization;

namespace ItsNearby.Modules.Search.Contracts;

/// <summary>
/// One result (03 §4.7 ResultCard), discriminated by <see cref="ResultKind"/>. Fields a kind doesn't carry are left
/// out of the JSON: POTENTIAL_SELLER cards never have a price, stock or model (SRCH-05.1), and service-area-only
/// providers never have a distance (LOC-05.1, they have <see cref="CoversYourArea"/>). Display details from the branch
/// (its name on an offer card, locality, hours, live status, phone, photo) come with ST-040 and ST-051 (DEC-019).
/// </summary>
public sealed record ResultCard
{
    /// <summary>EXACT_OFFER, PROVIDER or POTENTIAL_SELLER.</summary>
    public required string ResultKind { get; init; }

    /// <summary>
    /// The heading a client puts it under (DEC-114): NAMED (offers that name what was asked for), BUSINESS, RELATED or
    /// MAY_SELL. A search lists all of one group before the next, in the order the groups first appear.
    /// </summary>
    public required string Group { get; init; }

    /// <summary>FIRST_PARTY (THIRD_PARTY comes with the third-party adapter, OD-04).</summary>
    public required string Source { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OfferId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CatalogItemId { get; init; }

    /// <summary>
    /// The words of an offer's page address, from its English title (ST-066 design §2; <c>OfferSlug</c>); absent when
    /// that gives none. <see cref="Slug"/> is the business's.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OfferSlug { get; init; }

    /// <summary>The offer's title on an offer card; the branch's name on a branch card is <see cref="Name"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Brand { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    public required Guid BranchId { get; init; }

    public required Guid BusinessId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    /// <summary>
    /// The business's slug from the profile, so the card links to <c>/b/{slug}-{branchId}</c> directly (ST-042,
    /// DEC-041). Absent when the card was not hydrated from the profile, so clients treat it as optional.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Slug { get; init; }

    /// <summary>STOREFRONT, SERVICE_AREA_ONLY or HYBRID.</summary>
    public required string LocationType { get; init; }

    /// <summary>
    /// Straight-line, to 2 decimal places so clients can show "850 m" or "1.2 km" (UX-DS-16); storefront and hybrid
    /// only (07 SQ-2, LOC-05.1).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? DistanceKm { get; init; }

    /// <summary>
    /// Beside <see cref="DistanceKm"/> only: true when the storefront's point came from a geocoded address, not the
    /// owner's GPS, so clients show "~2.4 km" (01 §4.4, ST-051 UX §12). From the profile, as the name is.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsLocationApproximate { get; init; }

    /// <summary>True when a service area covers the origin and no distance is shown ("Serves your area").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CoversYourArea { get; init; }

    public required IReadOnlyList<CardCategory> Categories { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardPrice? Price { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStock? Stock { get; init; }

    /// <summary>
    /// A rental offer's availability and what it asks for (ST-112, RENT-06); absent on every other card. It is read
    /// when the page is answered and never ranked by.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardRental? Rental { get; init; }

    /// <summary>
    /// A place to stay (ST-114): present and true when its first category is a PG, hostel or service apartment. One
    /// with no distance is where people live, so its card says to call for the address, not that it serves the area.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsStay { get; init; }

    /// <summary>True only when stock is fresh and IN_STOCK or LOW_STOCK; always false for a potential seller.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AvailabilityConfirmed { get; init; }

    /// <summary>A potential seller's "Product availability not confirmed", in the request's language.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Disclaimer { get; init; }

    public required bool IsVerifiedProvider { get; init; }

    /// <summary>MANAGED, UNMANAGED or NEVER_MANAGED: clients show a stale-data notice for the last two.</summary>
    public required string ManagementStatus { get; init; }

    /// <summary>The branch's locality, in the request's language (ST-040 slice 2, from the profile).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LocalityName { get; init; }

    /// <summary>ACTIVE, TEMPORARILY_CLOSED or PERMANENTLY_CLOSED (01 §4.6: "Temporarily closed" on the card).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OperationalStatus { get; init; }

    /// <summary>
    /// Open now by the branch's hours, holidays and special hours (01 §4.6); absent on a potential seller's card and
    /// when hours are not provided.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OpenNow { get; init; }

    /// <summary>Today's hours in Asia/Kolkata, in order; empty on a day it doesn't open.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ResultCardHours>? TodayHours { get; init; }

    /// <summary>The provider's live status (01 §4.7), never for a closed or unmanaged business.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ResultCardLiveStatus? LiveStatus { get; init; }

    /// <summary>The platform rating; never merged with a third-party rating (REV-03).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardRating? Rating { get; init; }

    /// <summary>
    /// API-21.0: SIGN_IN_REQUIRED for a guest, AVAILABLE for a caller who passed the default policy; absent on a
    /// potential seller's card (03 §4.7: only if licensed; nothing is).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ContactAccess { get; init; }

    /// <summary>
    /// Whether the branch has a public primary phone, the one a card calls, for everyone, so a guest isn't asked to
    /// sign in for none (BUG-035); absent on a potential seller's card.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? HasPhone { get; init; }

    /// <summary>The branch's public primary phone, for a caller who passed the default policy only (ADR-12).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PrimaryPhone { get; init; }

    /// <summary>
    /// True for a caller who passed the default policy on a storefront or hybrid card; false for a guest and for a
    /// service-area provider (LOC-05); absent on a potential seller's card.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DirectionsAvailable { get; init; }

    /// <summary>Always false in V1: sponsored cards are a separate list behind a flag that is off (03 §4.7).</summary>
    public bool IsSponsored { get; init; }
}

public sealed record CardCategory(Guid Id, string Name);

/// <summary>"HH:mm"; a whole day closes at "24:00" (01 §4.6).</summary>
public sealed record ResultCardHours(string OpensAt, string ClosesAt);

/// <summary>AVAILABLE, BUSY or UNAVAILABLE, current until it expires (01 §4.7, PROV-06.1).</summary>
public sealed record ResultCardLiveStatus(
    string Status, DateTimeOffset SetAt, DateTimeOffset ExpiresAt, bool IsCurrent);

/// <summary>
/// A price (01 §5.2): FIXED, STARTING_AT ("from"), HOURLY or QUOTE (no amount, "Price on request"), in INR, with when
/// it was last confirmed and its freshness: FRESH, AGING or STALE (01 §5.4). ST-060 slice 3 (design §13.6), additive:
/// <see cref="MaxAmount"/> ends a STARTING_AT range ("₹299–₹999"), <see cref="Unit"/> is the provider's own unit in the
/// request's language where one exists ("₹1,500 / month"), <see cref="MinHours"/> an HOURLY price's minimum. None of
/// them on a QUOTE.
/// </summary>
public sealed record CardPrice(
    string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    string Freshness,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MaxAmount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MinHours = null);

/// <summary>Stock of a product offer and its freshness: a STALE stock is never shown as "In stock" (01 §3.3).</summary>
public sealed record CardStock(string Status, DateTimeOffset? ConfirmedAt, string Freshness);

/// <summary>
/// A rental on a card (ST-112; DEC-086): <see cref="State"/> is AVAILABLE, FROM_DATE, UNAVAILABLE, DUE_BACK or
/// NOT_CONFIRMED as of the answer, with the date of the second and fourth; the shortest rental as a number of HOUR,
/// DAY, WEEK or MONTH; and the papers to bring, of DRIVING_LICENCE, ID_PROOF and ADDRESS_PROOF.
/// </summary>
public sealed record CardRental(
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AvailableFrom,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ConfirmedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Minimum,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MinimumPeriod,
    IReadOnlyList<string> Papers)
{
    /// <summary>For a room in a PG, hostel or service apartment (ST-114); else absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStay? Stay { get; init; }
}

/// <summary>
/// A kind of room (ST-114): <see cref="For"/> is WOMEN, MEN or ANYONE, absent where the owner isn't asked; what is
/// included is of FOOD, WIFI, AC, ATTACHED_BATHROOM, LAUNDRY and HOUSEKEEPING.
/// </summary>
public sealed record CardStay(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? For,
    IReadOnlyList<string> Included);

public sealed record CardRating(CardPlatformRating Platform);

public sealed record CardPlatformRating(double Avg, int Count);
