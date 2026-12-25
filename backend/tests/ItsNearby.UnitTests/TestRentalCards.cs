using ItsNearby.Modules.Catalog.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>Catalog's rentals, for search's unit tests (ST-112): the cards by offer id, and what was asked.</summary>
internal sealed class TestRentalCards : IRentalCardSource
{
    public Dictionary<Guid, RentalCard> Rentals { get; } = [];

    public List<(IReadOnlyCollection<RentalQuestion> Offers, DateTimeOffset Now)> Requests { get; } = [];

    public Task<IReadOnlyDictionary<Guid, RentalCard>> ReadAsync(IReadOnlyCollection<RentalQuestion> offers,
        DateTimeOffset now, CancellationToken ct)
    {
        Requests.Add((offers, now));
        IReadOnlyDictionary<Guid, RentalCard> found = offers.Where(offer => Rentals.ContainsKey(offer.OfferId))
            .ToDictionary(offer => offer.OfferId, offer => Rentals[offer.OfferId]);
        return Task.FromResult(found);
    }
}
