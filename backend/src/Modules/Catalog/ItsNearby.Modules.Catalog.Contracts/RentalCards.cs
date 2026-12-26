using System.Text.Json.Serialization;

namespace ItsNearby.Modules.Catalog.Contracts;

/// <summary>
/// What search shows of the rentals on its page (ST-112, RENT-06), read from Catalog when the page is answered: an
/// indexed copy could still say "available" after it ended (INV-06). Search ranks by none of it (INV-02, DEC-088).
/// </summary>
public interface IRentalCardSource
{
    /// <summary>
    /// By offer id, for those of the offers that are rentals and public now; without a query when no category given is
    /// a rental.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, RentalCard>> ReadAsync(IReadOnlyCollection<RentalQuestion> offers,
        DateTimeOffset now, CancellationToken ct);
}

/// <summary>An offer and its categories, as its search document has them.</summary>
public sealed record RentalQuestion(Guid OfferId, IReadOnlyList<Guid> CategoryIds);

/// <summary>A rental on a card: whether it can be had, its shortest rental, and the papers its shop asks for.</summary>
/// <param name="Availability">As its own page says it.</param>
/// <param name="Minimum">The shortest rental, in <paramref name="MinimumPeriod"/>s; both or neither.</param>
/// <param name="MinimumPeriod">HOUR, DAY, WEEK or MONTH.</param>
/// <param name="Papers">Of DRIVING_LICENCE, ID_PROOF and ADDRESS_PROOF, in that order.</param>
public sealed record RentalCard(RentalAvailabilityDto Availability, int? Minimum, string? MinimumPeriod,
    IReadOnlyList<string> Papers)
{
    /// <summary>For a room in a PG, hostel or service apartment (ST-114); else null.</summary>
    public StayDto? Stay { get; init; }
}

/// <summary>A kind of room (ST-114): who can stay, and what the rent includes.</summary>
/// <param name="For">WOMEN, MEN or ANYONE; null where the owner isn't asked (service apartments).</param>
/// <param name="Included">Of FOOD, WIFI, AC, ATTACHED_BATHROOM, LAUNDRY and HOUSEKEEPING, in that order.</param>
public sealed record StayDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? For,
    IReadOnlyList<string> Included);

/// <summary>A rental's availability in an answer: guests and owners read the same state.</summary>
/// <param name="State">AVAILABLE, FROM_DATE, UNAVAILABLE, DUE_BACK or NOT_CONFIRMED (DEC-086).</param>
/// <param name="AvailableFrom">With <c>FROM_DATE</c> and <c>DUE_BACK</c>: the date, in India.</param>
/// <param name="ConfirmedAt">When the owner last said it.</param>
/// <param name="CurrentUntil">With <c>AVAILABLE</c>: when it stops being current.</param>
public sealed record RentalAvailabilityDto(
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AvailableFrom,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ConfirmedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CurrentUntil);
