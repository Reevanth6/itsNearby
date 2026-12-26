using System.Text.Json;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// ST-112: <see cref="IRentalCardSource"/> from the public offers, by the same rule as the item's page
/// (<see cref="PublicOfferCards"/>). The deposit and "anything else" stay on the page: they are free text.
/// </summary>
public sealed class RentalCards(PublicOfferStore store, ICategoryRuleSource rules) : IRentalCardSource
{
    private static readonly (string Key, string Paper)[] Papers =
    [
        ("rental_driving_licence", "DRIVING_LICENCE"), ("rental_id_proof", "ID_PROOF"),
        ("rental_address_proof", "ADDRESS_PROOF")
    ];

    public async Task<IReadOnlyDictionary<Guid, RentalCard>> ReadAsync(IReadOnlyCollection<RentalQuestion> offers,
        DateTimeOffset now, CancellationToken ct)
    {
        var book = await rules.GetAsync(ct);
        var rentals = offers.Where(offer => offer.CategoryIds.Any(id => RentalRules.IsRental(book.Find(id))))
            .Select(offer => offer.OfferId).ToList();
        if (rentals.Count == 0) return new Dictionary<Guid, RentalCard>();
        var reading = new PublicOfferCards.Reading(book, now, "en"); // no text of the offer is read
        // An offer moved out of the rental categories since it was indexed has no availability, so it has no card here.
        return (await store.OffersAsync(rentals, ct))
            .Select(offer => (offer.Id, Card: reading.AvailabilityOf(offer) is { } availability
                ? CardOf(availability, offer.Attributes) with { Stay = reading.StayOf(offer) }
                : null))
            .Where(rental => rental.Card is not null)
            .ToDictionary(rental => rental.Id, rental => rental.Card!);
    }

    internal static RentalCard CardOf(RentalAvailabilityDto availability, string attributes)
    {
        using var document = JsonDocument.Parse(attributes);
        var terms = document.RootElement;
        var (minimum, period) = MinimumOf(terms);
        return new RentalCard(availability, minimum, period,
            Papers.Where(paper => terms.TryGetProperty(paper.Key, out var isAsked)
                                  && isAsked.ValueKind == JsonValueKind.True).Select(paper => paper.Paper).ToList());
    }

    /// <summary>
    /// RentalRules stores both or neither, and a whole number. Anything else is left out: one offer's bad data must not
    /// fail the search page it is on.
    /// </summary>
    private static (int? Minimum, string? Period) MinimumOf(JsonElement terms) =>
        terms.TryGetProperty(RentalRules.MinimumKey, out var minimum) && minimum.ValueKind == JsonValueKind.Number
        && minimum.TryGetDecimal(out var count) && count is >= 1 and <= RentalRules.MaxMinimum
        && count == decimal.Truncate(count)
        && terms.TryGetProperty(RentalRules.MinimumPeriodKey, out var period)
        && period.ValueKind == JsonValueKind.String
            ? (decimal.ToInt32(count), period.GetString())
            : (null, null);
}
