using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The price details an offer card shows and ranking never reads (ST-060 design §13.6, §17; A-12, A-13): a range's
/// upper end, the unit in English and Kannada, an hourly price's minimum hours.
/// </summary>
internal sealed record OfferPriceDetails(decimal? MaxAmount, string? Unit, string? UnitKn, short? MinHours);

/// <summary>
/// Reads <see cref="OfferPriceDetails"/> for a page's offers only, by id, so the candidate SQL, which reads up to
/// <see cref="SearchOptions.RankCandidateLimit"/> rows a ring, carries none of these columns (A-13).
/// </summary>
internal interface IOfferCardPrices
{
    /// <summary>
    /// By offer id; an offer whose document is gone has none, and its card shows the price without them.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, OfferPriceDetails>> ReadAsync(IReadOnlyCollection<Guid> offerIds,
        CancellationToken ct);
}

/// <summary>One primary-key read of at most a page of documents.</summary>
internal sealed class PostgresOfferCardPrices(IDbConnectionFactory database) : IOfferCardPrices
{
    private const string ReadSql = """
        SELECT id, price_max_amount AS maxAmount, price_unit AS unit, price_unit_kn AS unitKn,
               price_min_hours AS minHours
        FROM search.search_documents WHERE id = ANY(@offerIds) AND doc_kind = 'OFFER'
        """;

    public async Task<IReadOnlyDictionary<Guid, OfferPriceDetails>> ReadAsync(IReadOnlyCollection<Guid> offerIds,
        CancellationToken ct)
    {
        if (offerIds.Count == 0) return new Dictionary<Guid, OfferPriceDetails>();
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<PriceRow>(new CommandDefinition(ReadSql,
            new { offerIds = offerIds.ToArray() }, cancellationToken: ct));
        return rows.ToDictionary(row => row.Id, row => new OfferPriceDetails(row.MaxAmount, row.Unit, row.UnitKn,
            row.MinHours));
    }

    private sealed record PriceRow(Guid Id, decimal? MaxAmount, string? Unit, string? UnitKn, short? MinHours);
}
