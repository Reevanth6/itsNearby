using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// An item's texts as they are read for barred words (BUG-100 design §2): its own and its catalog item's, which a
/// title of its own may cover but search still reads; the attributes, but for a rental's and a room's terms, which are
/// codes; and what its batches say. An item is held whole, as it is its texts.
/// </summary>
public static class OfferTextCheck
{
    public const string JobType = "catalog.check-words";

    public static readonly ScreenedTable Offers = new("catalog.offers", "catalog.offer_holds", $"""
        SELECT offer.id, offer.business_id AS businessId, '{HeldTexts.Item}' AS field,
               array_remove(ARRAY[offer.title_override, offer.title_override_kn, item.canonical_name,
                 item.canonical_name_kn, item.brand, item.model, offer.description, offer.description_kn,
                 offer.price_unit, offer.price_unit_kn], NULL)
               || ARRAY(SELECT attribute.value #>> ARRAY[]::text[]
                        FROM jsonb_each(item.attributes || offer.attributes) AS attribute
                        WHERE jsonb_typeof(attribute.value) = 'string' AND attribute.key !~ '^(rental|stay)_'
                        ORDER BY attribute.key)
               || ARRAY(SELECT detail.value #>> ARRAY[]::text[]
                        FROM jsonb_array_elements(offer.batches) WITH ORDINALITY AS batch(value, position)
                        CROSS JOIN LATERAL jsonb_each(batch.value) AS detail
                        WHERE jsonb_typeof(detail.value) = 'string'
                        ORDER BY batch.position, detail.key) AS texts
        FROM catalog.offers offer
        JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
        WHERE offer.id = ANY(@ids)
        """);

    public static Task CheckAsync(OfferWrite write, Guid offerId, CancellationToken ct) =>
        TextHolds.CheckAsync(write.Connection, write.Transaction, Offers, [offerId], ct);
}
