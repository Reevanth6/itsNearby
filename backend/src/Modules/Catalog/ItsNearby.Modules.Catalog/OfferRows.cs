using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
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
    public string? RentalStatus { get; init; }
    public DateOnly? RentalAvailableFrom { get; init; }
    public DateTime? RentalConfirmedAt { get; init; }
    public string Attributes { get; init; } = "{}";
    public string Batches { get; init; } = "[]";
    public DateTime? ValidUntil { get; init; }
    public DateTime? PublishedAt { get; init; }
    public DateTime? ExpiredAt { get; init; }
    public int Version { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }

    public OfferOwnership Ownership => new(BranchId, BusinessId);
}

/// <summary>Which offers of a branch a list reads (design §9.2), a page of <c>Take</c> rows.</summary>
public sealed record OfferListQuery(Guid BranchId, string? Status, string? TextPattern, Guid? Before, int Take)
{
    /// <summary>The one category to list (DEC-062); null for all.</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>The one stock status to list (DEC-062); null for all.</summary>
    public string? StockStatus { get; init; }

    /// <summary>The <c>freshness</c> filter with the moment and state it compares against; null for none.</summary>
    public FreshnessQuery? Freshness { get; init; }

    /// <summary>The windows the freshness and stock filters read; null when neither is asked for.</summary>
    public CategoryWindows? Windows { get; init; }
}

/// <summary>
/// The freshness filter in SQL (security code review C-7): the filter, the moment, the business's state.
/// </summary>
public sealed record FreshnessQuery(string Filter, DateTimeOffset Now, bool IsManaged,
    DateTimeOffset? ManagementChangedAt);

/// <summary>
/// Per category: its id, its price, stock and service-details windows, and whether it tracks stock (Taxonomy's
/// snapshot, passed in: no Catalog SQL reads Taxonomy's tables, ARC-02.3); then the defaults. A category missing from
/// the lists reads the defaults and no stock tracking, as <see cref="OfferDtos"/> reads one no longer visible.
/// </summary>
public sealed record CategoryWindows(Guid[] CategoryIds, TimeSpan[] PriceWindows, TimeSpan[] StockWindows,
    TimeSpan[] ServiceDetailsWindows, bool[] AreStockTracked, CategoryFreshness Defaults)
{
    /// <summary>Which of the categories are rentals, and how long each one's "available" is current (ST-111).</summary>
    public bool[] AreRentals { get; init; } = [];
    public TimeSpan[] AvailabilityWindows { get; init; } = [];
}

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
               offer.service_details_confirmed_at AS serviceDetailsConfirmedAt, offer.rental_status AS rentalStatus,
               offer.rental_available_from AS rentalAvailableFrom, offer.rental_confirmed_at AS rentalConfirmedAt,
               offer.attributes::text AS attributes,
               offer.batches::text AS batches, offer.valid_until AS validUntil, offer.published_at AS publishedAt,
               offer.expired_at AS expiredAt, offer.version, offer.created_at AS createdAt,
               offer.updated_at AS updatedAt,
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
    /// A copy's sources (design §23.12): the named offers of the branch and business, REMOVED ones too (named as 422,
    /// S-4), locked <c>FOR SHARE</c> in id order (§14). An id missing from the answer is not the caller's: the 404.
    /// </summary>
    public static Task<IReadOnlyList<OfferRow>> SourcesAsync(OfferWrite write, OfferOwnership source,
        IReadOnlyList<Guid> offerIds, CancellationToken ct) =>
        QueryAsync(write.Connection, new CommandDefinition(SelectOffer + """
             WHERE offer.id = ANY(@offerIds) AND offer.branch_id = @BranchId AND offer.business_id = @BusinessId
             ORDER BY offer.id
             FOR SHARE OF offer
            """, new { offerIds = offerIds.ToArray(), source.BranchId, source.BusinessId }, write.Transaction,
            cancellationToken: ct));

    /// <summary>The offers a copy just wrote, as the write left them, for its answer.</summary>
    public static Task<IReadOnlyList<OfferRow>> WrittenAsync(OfferWrite write, Guid branchId,
        IReadOnlyList<Guid> offerIds, CancellationToken ct) =>
        QueryAsync(write.Connection, new CommandDefinition(SelectOffer + """
             WHERE offer.id = ANY(@offerIds) AND offer.branch_id = @branchId
            """, new { offerIds = offerIds.ToArray(), branchId }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// A page of a branch's offers, newest first (UUIDv7 ids), never REMOVED. The <c>freshness</c> filter is applied
    /// here, so a page reads only its own rows (C-7). It states <see cref="Taxonomy.Contracts.OfferFreshness"/>'s
    /// "not FRESH" again: expired, an unmanaged business, never confirmed, confirmed before the business changed hands,
    /// or older than the window; for stock, only an offer that has stock as <see cref="OfferDtos"/> shows it; for
    /// service details, only a service; for availability, only a rental that <see cref="RentalAvailability"/> reads as
    /// not confirmed or due back.
    /// <c>stockStatus</c> lists an offer whose answer shows that stock: a product's stored status in any category, as
    /// <see cref="OfferDtos"/> shows it even where the category tracks none, and an unset one as UNKNOWN where it
    /// does (DEC-062).
    /// <c>OfferListTests</c> pins that both agree at the window's exact end. Change both together.
    /// </summary>
    public static Task<IReadOnlyList<OfferRow>> ListAsync(NpgsqlConnection connection, OfferListQuery query,
        CancellationToken ct)
    {
        var freshness = query.Freshness;
        var windows = query.Windows;
        return QueryAsync(connection, new CommandDefinition(SelectOffer + $"""
             LEFT JOIN unnest(@categoryIds::uuid[], @priceWindows::interval[], @stockWindows::interval[],
                              @detailsWindows::interval[], @areStockTracked::boolean[], @areRentals::boolean[],
                              @availabilityWindows::interval[])
               AS window_of (category_id, price_window, stock_window, details_window, is_stock_tracked, is_rental,
                             availability_window)
               ON window_of.category_id = item.category_id
             WHERE offer.branch_id = @BranchId AND offer.status <> '{OfferStatuses.Removed}'
               AND (@Status::text IS NULL OR offer.status = @Status)
               AND (@before::uuid IS NULL OR offer.id < @before)
               AND (@CategoryId::uuid IS NULL OR item.category_id = @CategoryId)
               AND (@StockStatus::text IS NULL
                    OR (item.kind = '{ItemKinds.Product}'
                        AND (offer.stock_status = @StockStatus
                             OR (@StockStatus = '{StockStatuses.Unknown}' AND offer.stock_status IS NULL
                                 AND coalesce(window_of.is_stock_tracked, false)))))
               AND (@TextPattern::text IS NULL
                    OR coalesce(offer.title_override, item.canonical_name) ILIKE @TextPattern ESCAPE '\'
                    OR coalesce(offer.title_override_kn, item.canonical_name_kn) ILIKE @TextPattern ESCAPE '\'
                    OR item.brand ILIKE @TextPattern ESCAPE '\' OR item.model ILIKE @TextPattern ESCAPE '\'
                    OR offer.sku ILIKE @TextPattern ESCAPE '\')
               AND (@filter::text IS NULL
                    OR (@filter = '{OfferFreshnessFilters.StalePrice}'
                        AND (NOT @isManaged OR offer.valid_until <= @now::timestamptz
                             OR offer.price_confirmed_at IS NULL
                             OR offer.price_confirmed_at <= @managedSince::timestamptz
                             OR offer.price_confirmed_at < @now::timestamptz
                                - coalesce(window_of.price_window, @defaultPriceWindow::interval)))
                    OR (@filter = '{OfferFreshnessFilters.StaleStock}'
                        AND item.kind = '{ItemKinds.Product}'
                        AND (coalesce(window_of.is_stock_tracked, false) OR offer.stock_status IS NOT NULL)
                        AND (NOT @isManaged OR offer.valid_until <= @now::timestamptz
                             OR offer.stock_confirmed_at IS NULL
                             OR offer.stock_confirmed_at <= @managedSince::timestamptz
                             OR offer.stock_confirmed_at < @now::timestamptz
                                - coalesce(window_of.stock_window, @defaultStockWindow::interval)))
                    OR (@filter = '{OfferFreshnessFilters.StaleDetails}'
                        AND item.kind = '{ItemKinds.Service}'
                        AND (NOT @isManaged OR offer.valid_until <= @now::timestamptz
                             OR offer.service_details_confirmed_at IS NULL
                             OR offer.service_details_confirmed_at <= @managedSince::timestamptz
                             OR offer.service_details_confirmed_at < @now::timestamptz
                                - coalesce(window_of.details_window, @defaultDetailsWindow::interval)))
                    OR (@filter = '{OfferFreshnessFilters.StaleAvailability}' AND window_of.is_rental
                        AND (NOT @isManaged OR offer.rental_status IS NULL
                             OR offer.rental_confirmed_at <= @managedSince::timestamptz
                             OR (offer.rental_status = '{RentalStatuses.Available}'
                                 AND offer.rental_confirmed_at < @now::timestamptz - window_of.availability_window)
                             OR offer.rental_available_from
                                <= (@now::timestamptz AT TIME ZONE 'Asia/Kolkata')::date)))
             ORDER BY offer.id DESC
             LIMIT @Take
            """, new
        {
            query.BranchId, query.Status, query.TextPattern, before = query.Before, query.Take, query.CategoryId,
            query.StockStatus, filter = freshness?.Filter, now = freshness?.Now,
            isManaged = freshness?.IsManaged ?? true, managedSince = freshness?.ManagementChangedAt,
            categoryIds = windows?.CategoryIds ?? [],
            priceWindows = windows?.PriceWindows ?? [], stockWindows = windows?.StockWindows ?? [],
            detailsWindows = windows?.ServiceDetailsWindows ?? [], areStockTracked = windows?.AreStockTracked ?? [],
            defaultPriceWindow = windows?.Defaults.PriceFreshFor, defaultStockWindow = windows?.Defaults.StockFreshFor,
            defaultDetailsWindow = windows?.Defaults.ServiceDetailsFreshFor,
            areRentals = windows?.AreRentals ?? [], availabilityWindows = windows?.AvailabilityWindows ?? []
        }, cancellationToken: ct));
    }

    /// <summary>
    /// The categories of a branch's offers (at most <c>Catalog:MaxOffersPerBranch</c> rows read, nothing parsed): the
    /// freshness filter's first pass, so it passes only their windows (C-7).
    /// </summary>
    public static async Task<IReadOnlyList<Guid>> CategoriesAsync(NpgsqlConnection connection, Guid branchId,
        CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT DISTINCT item.category_id
            FROM catalog.offers offer
            JOIN catalog.catalog_items item ON item.id = offer.catalog_item_id
            WHERE offer.branch_id = @branchId AND offer.status <> '{OfferStatuses.Removed}'
            """, new { branchId }, cancellationToken: ct))).ToList();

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
    /// The items of <see cref="UsableItemAsync"/>'s rule among these, in one statement, held <c>FOR KEY SHARE</c> in
    /// id order (design §14, §23.12); an item missing from the answer is not usable now.
    /// </summary>
    public static async Task<IReadOnlyList<ItemRow>> UsableItemsAsync(OfferWrite write, IReadOnlyList<Guid> itemIds,
        Guid businessId, CancellationToken ct) =>
        (await write.Connection.QueryAsync<ItemRow>(new CommandDefinition($"""
            SELECT {ItemColumns} FROM catalog.catalog_items item
            WHERE item.id = ANY(@itemIds) AND item.is_active
              AND (item.owner_business_id = @businessId OR item.owner_business_id IS NULL)
            ORDER BY item.id
            FOR KEY SHARE
            """, new { itemIds = itemIds.ToArray(), businessId }, write.Transaction, cancellationToken: ct))).ToList();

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
