using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Catalog's part of a person's file (ID-05.3; ST-115 design §4): the products and services of the businesses whose
/// data is theirs (<see cref="IPersonalBusinesses"/>), as they entered them. Never who of the business changed one.
/// </summary>
internal sealed class OffersDataPart(IPersonalBusinesses businesses) : IPersonalDataPart
{
    public string Section => "offers";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
    {
        var own = await businesses.OwnAsync(reader.Connection, reader.Transaction, reader.UserId, ct);
        return await reader.ListAsync<OfferInFile>("offers", """
            SELECT offer.business_id AS businessId, offer.branch_id AS branchId, item.kind,
                   coalesce(offer.title_override, item.canonical_name) AS name,
                   coalesce(offer.title_override_kn, item.canonical_name_kn) AS nameKn, item.brand, item.model,
                   offer.description, offer.description_kn AS descriptionKn, offer.sku, offer.status,
                   offer.price_type AS priceType, offer.price_amount AS priceAmount,
                   offer.price_max_amount AS priceMaxAmount, offer.price_unit AS priceUnit,
                   offer.stock_status AS stockStatus, offer.stock_quantity AS stockQuantity,
                   offer.attributes::text AS detailsJson, offer.batches::text AS batchesJson,
                   offer.created_at AS createdAt, offer.removed_at AS removedAt
            FROM catalog.offers offer JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
            WHERE offer.business_id = ANY(@own) ORDER BY offer.created_at DESC, offer.id DESC
            """, new { own = own.Ids.ToArray() }, ct);
    }

    private sealed record OfferInFile
    {
        public Guid BusinessId { get; init; }
        public Guid BranchId { get; init; }
        public required string Kind { get; init; }
        public required string Name { get; init; }
        public string? NameKn { get; init; }
        public string? Brand { get; init; }
        public string? Model { get; init; }
        public string? Description { get; init; }
        public string? DescriptionKn { get; init; }
        public string? Sku { get; init; }
        public required string Status { get; init; }
        public required string PriceType { get; init; }
        public decimal? PriceAmount { get; init; }
        public decimal? PriceMaxAmount { get; init; }
        public string? PriceUnit { get; init; }
        public string? StockStatus { get; init; }
        public int? StockQuantity { get; init; }
        public DateTime CreatedAt { get; init; }
        public DateTime? RemovedAt { get; init; }
        public JsonNode? Details => JsonNode.Parse(DetailsJson);
        public JsonNode? Batches => JsonNode.Parse(BatchesJson);

        [JsonIgnore]
        public string DetailsJson { get; init; } = "{}";

        [JsonIgnore]
        public string BatchesJson { get; init; } = "[]";
    }
}
