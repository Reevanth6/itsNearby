using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// The page's offer price details, for search's unit tests (ST-060 slice 3): <see cref="Prices"/> by offer id, and the
/// offer ids each read asked for.
/// </summary>
internal sealed class TestOfferCardPrices : IOfferCardPrices
{
    public Dictionary<Guid, OfferPriceDetails> Prices { get; } = [];

    public List<IReadOnlyCollection<Guid>> Requests { get; } = [];

    public Task<IReadOnlyDictionary<Guid, OfferPriceDetails>> ReadAsync(IReadOnlyCollection<Guid> offerIds,
        CancellationToken ct)
    {
        Requests.Add(offerIds);
        IReadOnlyDictionary<Guid, OfferPriceDetails> found = offerIds.Where(Prices.ContainsKey)
            .ToDictionary(id => id, id => Prices[id]);
        return Task.FromResult(found);
    }
}
