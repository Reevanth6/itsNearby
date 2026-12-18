using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Catalog;

/// <summary>An item as an offer write reads it (03 §3.4 <c>catalog_items</c>).</summary>
public sealed record ItemRow
{
    public Guid Id { get; init; }
    public Guid CategoryId { get; init; }
    public required string Kind { get; init; }
    public required string CanonicalName { get; init; }
    public string? CanonicalNameKn { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? Gtin { get; init; }
    public string Attributes { get; init; } = "{}";
    public required string IdentityKey { get; init; }
}

/// <summary>An offer with its item, as the provider APIs read it (design §9.2).</summary>
public sealed record OfferRow
{
    public Guid Id { get; init; }
    public Guid BusinessId { get; init; }
    public Guid BranchId { get; init; }
    public required ItemRow Item { get; init; }
    public string? TitleOverride { get; init; }
    public string? TitleOverrideKn { get; init; }
    public string? Description { get; init; }
    public string? DescriptionKn { get; init; }
    public string? Sku { get; init; }
    public required string Status { get; init; }
    public required OfferPrice Price { get; init; }
    public DateTime? PriceConfirmedAt { get; init; }
    public string? StockStatus { get; init; }
    public int? StockQuantity { get; init; }
    public DateTime? StockConfirmedAt { get; init; }
    public DateTime? ServiceDetailsConfirmedAt { get; init; }
    public string Attributes { get; init; } = "{}";
    public string Batches { get; init; } = "[]";
    public DateTime? ValidUntil { get; init; }
    public DateTime? PublishedAt { get; init; }
    public int Version { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }

    public OfferOwnership Ownership => new(BranchId, BusinessId);
}

/// <summary>Which offers of a branch a list reads (design §9.2).</summary>
public sealed record OfferListQuery(Guid BranchId, string? Status, string? TextPattern, Guid? Before, int? Take);

/// <summary>
/// The reads of <c>catalog.offers</c> and <c>catalog.catalog_items</c> (ST-060 slice 1). Catalog's own tables only
/// (ARC-02.3); the branch and its business come from Provider's contract.
/// </summary>
public static class OfferRows
{
    private const string ItemColumns = """
        item.id, item.category_id AS categoryId, item.kind, item.canonical_name AS canonicalName,
        item.canonical_name_kn AS canonicalNameKn, item.brand, item.model, item.gtin,
        item.attributes::text AS attributes, item.identity_key AS identityKey
        """;

    // Dapper splits each row at "id" and at "type": the offer, its item, then its price (OfferPrice's constructor).
    private const string SelectOffer = $"""
        SELECT offer.id, offer.business_id AS businessId, offer.branch_id AS branchId,
               offer.title_override AS titleOverride, offer.title_override_kn AS titleOverrideKn,
               offer.description, offer.description_kn AS descriptionKn, offer.sku, offer.status,
               offer.price_confirmed_at AS priceConfirmedAt, offer.stock_status AS stockStatus,
               offer.stock_quantity AS stockQuantity, offer.stock_confirmed_at AS stockConfirmedAt,
               offer.service_details_confirmed_at AS serviceDetailsConfirmedAt, offer.attributes::text AS attributes,
               offer.batches::text AS batches, offer.valid_until AS validUntil, offer.published_at AS publishedAt,
               offer.version, offer.created_at AS createdAt, offer.updated_at AS updatedAt,
               {ItemColumns},
               offer.price_type AS type, offer.price_amount AS amount, offer.price_max_amount AS maxAmount,
               offer.price_unit AS unit, offer.price_unit_kn AS unitKn, offer.price_min_hours::int AS minHours,
               offer.mrp_amount AS mrp
        FROM catalog.offers offer
        JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
        """;

    /// <summary>
    /// The offer's branch, business and status, unlocked: what the first permission check needs (S-1).
    /// </summary>
    public static Task<OfferOwnership?> OwnershipAsync(NpgsqlConnection connection, Guid offerId,
        CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<OfferOwnership>(new CommandDefinition($"""
            SELECT branch_id AS branchId, business_id AS businessId FROM catalog.offers
            WHERE id = @offerId AND status <> '{OfferStatuses.Removed}'
            """, new { offerId }, cancellationToken: ct));

    /// <summary>
    /// One offer, of the branch when one is named, unless REMOVED; locked <c>FOR NO KEY UPDATE</c> when in a
    /// transaction.
    /// </summary>
    public static async Task<OfferRow?> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid offerId, Guid? branchId, CancellationToken ct)
    {
        var sql = SelectOffer + $"""
             WHERE offer.id = @offerId AND (@branchId::uuid IS NULL OR offer.branch_id = @branchId)
               AND offer.status <> '{OfferStatuses.Removed}'
            """ + (transaction is null ? "" : " FOR NO KEY UPDATE OF offer");
        return (await QueryAsync(connection, new CommandDefinition(sql, new { offerId, branchId }, transaction,
            cancellationToken: ct))).SingleOrDefault();
    }

    /// <summary>
    /// A branch's offers, newest first (UUIDv7 ids), never REMOVED. <c>Take</c> null reads every one, which the branch
    /// limit bounds (<c>Catalog:MaxOffersPerBranch</c>), for a filter on freshness that SQL can't apply (design §9.2).
    /// </summary>
    public static Task<IReadOnlyList<OfferRow>> ListAsync(NpgsqlConnection connection, OfferListQuery query,
        CancellationToken ct) =>
        QueryAsync(connection, new CommandDefinition(SelectOffer + $"""
             WHERE offer.branch_id = @BranchId AND offer.status <> '{OfferStatuses.Removed}'
               AND (@Status::text IS NULL OR offer.status = @Status)
               AND (@before::uuid IS NULL OR offer.id < @before)
               AND (@TextPattern::text IS NULL
                    OR coalesce(offer.title_override, item.canonical_name) ILIKE @TextPattern ESCAPE '\'
                    OR coalesce(offer.title_override_kn, item.canonical_name_kn) ILIKE @TextPattern ESCAPE '\'
                    OR item.brand ILIKE @TextPattern ESCAPE '\' OR item.model ILIKE @TextPattern ESCAPE '\'
                    OR offer.sku ILIKE @TextPattern ESCAPE '\')
             ORDER BY offer.id DESC
             LIMIT @Take
            """, new { query.BranchId, query.Status, query.TextPattern, before = query.Before, query.Take },
            cancellationToken: ct));

    private static async Task<IReadOnlyList<OfferRow>> QueryAsync(NpgsqlConnection connection,
        CommandDefinition command) =>
        (await connection.QueryAsync<OfferRow, ItemRow, OfferPrice, OfferRow>(command,
            (offer, item, price) => offer with { Item = item, Price = price }, splitOn: "id,type")).ToList();

    /// <summary>
    /// An item this business may offer: its own or a platform item, active (§9.1); else null, the 404.
    /// </summary>
    public static Task<ItemRow?> UsableItemAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid itemId, Guid businessId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ItemRow>(new CommandDefinition($"""
            SELECT {ItemColumns} FROM catalog.catalog_items item
            WHERE item.id = @itemId AND item.is_active
              AND (item.owner_business_id = @businessId OR item.owner_business_id IS NULL)
            FOR KEY SHARE
            """, new { itemId, businessId }, transaction, cancellationToken: ct));

    /// <summary>
    /// The business's own item with this identity key (S-1: never by the key alone), held <c>FOR KEY SHARE</c> so the
    /// purge can't delete it under the offer that points at it (§23.4.1).
    /// </summary>
    public static Task<ItemRow?> OwnItemAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid businessId, string identityKey, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<ItemRow>(new CommandDefinition($"""
            SELECT {ItemColumns} FROM catalog.catalog_items item
            WHERE coalesce(item.owner_business_id, '00000000-0000-0000-0000-000000000000') = @businessId
              AND item.identity_key = @identityKey
            FOR KEY SHARE
            """, new { businessId, identityKey }, transaction, cancellationToken: ct));
}

/// <summary>Where an offer belongs, read from its own row (S-1).</summary>
public sealed record OfferOwnership(Guid BranchId, Guid BusinessId);
