using Dapper;
using Npgsql;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// A write in one offer transaction: its connection and transaction, who writes, and the server's moment.
/// </summary>
public sealed record OfferWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
    DateTimeOffset Now);

/// <summary>The offer's own columns as one write stores them (after merging, design §9.3).</summary>
public sealed record OfferValues(
    Guid CatalogItemId,
    string? TitleOverride,
    string? TitleOverrideKn,
    string? Description,
    string? DescriptionKn,
    string? Sku,
    OfferPrice Price,
    string? StockStatus,
    int? StockQuantity,
    string AttributesJson,
    string BatchesJson,
    DateTimeOffset? ValidUntil);

/// <summary>Which facts a write states, so the server sets their confirmation time (§7, CAT-06).</summary>
public sealed record Confirmations(string? PriceChange, bool StatesStock, bool StatesServiceDetails);

/// <summary>A new item of the business (design §9.1), found or created by its identity key.</summary>
public sealed record NewItem(Guid Id, Guid BusinessId, ItemIdentityParts Parts, string? NameKn, string? Gtin,
    string AttributesJson, string IdentityKey);

/// <summary>
/// The writes of an offer (ST-060 slice 1): the offer row in one statement (one request moves its version once), and
/// its histories, in the caller's transaction (CS-47). Locks follow design §14: the caller already holds the business
/// and the branch; then the offer, then items and histories (inserts).
/// </summary>
public static class OfferWrites
{
    /// <summary>The history <c>change_kind</c> values (03 §3.4).</summary>
    public const string PriceSet = "SET";
    public const string PriceChanged = "CHANGED";
    public const string PriceReconfirmed = "RECONFIRMED";

    /// <summary>Offers not REMOVED in the branch, under the branch lock, so the limit is exact (§14, CS-46).</summary>
    public static Task<int> CountInBranchAsync(OfferWrite write, Guid branchId, CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
            SELECT count(*)::int FROM catalog.offers
            WHERE branch_id = @branchId AND status <> '{OfferStatuses.Removed}'
            """, new { branchId }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// The business's own items (S-5), counted under the business <c>FOR SHARE</c> lock: sibling branches' creates may
    /// each pass it once at the same moment, so it bounds floods rather than setting an exact quota (stated, §23.3).
    /// </summary>
    public static Task<int> CountItemsAsync(OfferWrite write, Guid businessId, CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*)::int FROM catalog.catalog_items
            WHERE coalesce(owner_business_id, '00000000-0000-0000-0000-000000000000') = @businessId
            """, new { businessId }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// Inserts the item unless the business already has one with its key: two branches creating the same item at once
    /// share it (the second waits on the unique index, then finds the first's).
    /// </summary>
    public static Task InsertItemAsync(OfferWrite write, NewItem item, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO catalog.catalog_items (id, category_id, kind, canonical_name, canonical_name_kn, brand, model,
              gtin, attributes, identity_key, origin, owner_business_id)
            VALUES (@Id, @categoryId, @kind, @name, @NameKn, @brand, @model, @Gtin, @AttributesJson::jsonb,
              @IdentityKey, '{CatalogSources.ProviderOrigin}', @BusinessId)
            ON CONFLICT (coalesce(owner_business_id, '00000000-0000-0000-0000-000000000000'), identity_key)
              DO NOTHING
            """, new
        {
            item.Id, categoryId = item.Parts.CategoryId, kind = item.Parts.Kind, name = item.Parts.Name, item.NameKn,
            brand = item.Parts.Brand, model = item.Parts.Model, item.Gtin, item.AttributesJson, item.IdentityKey,
            item.BusinessId
        }, write.Transaction, cancellationToken: ct));

    /// <summary>
    /// Whether the branch has another offer, not REMOVED, for the item (<c>ux_offer_branch_item_active</c>).
    /// </summary>
    public static Task<bool> HasOfferForItemAsync(OfferWrite write, Guid branchId, Guid itemId, Guid? exceptOfferId,
        CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            SELECT EXISTS (SELECT 1 FROM catalog.offers
                           WHERE branch_id = @branchId AND catalog_item_id = @itemId
                             AND status <> '{OfferStatuses.Removed}' AND id IS DISTINCT FROM @exceptOfferId)
            """, new { branchId, itemId, exceptOfferId }, write.Transaction, cancellationToken: ct));

    /// <summary>Whether another offer of the branch, not REMOVED, has the SKU (<c>ux_offer_branch_sku</c>).</summary>
    public static Task<bool> HasSkuAsync(OfferWrite write, Guid branchId, string sku, Guid? exceptOfferId,
        CancellationToken ct) =>
        write.Connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            SELECT EXISTS (SELECT 1 FROM catalog.offers
                           WHERE branch_id = @branchId AND sku = @sku AND status <> '{OfferStatuses.Removed}'
                             AND id IS DISTINCT FROM @exceptOfferId)
            """, new { branchId, sku, exceptOfferId }, write.Transaction, cancellationToken: ct));

    /// <summary>A new DRAFT offer (slice 1 creates drafts only, design §20).</summary>
    public static Task InsertAsync(OfferWrite write, OfferIds ids, OfferValues values, Confirmations confirmations,
        CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO catalog.offers (id, business_id, branch_id, catalog_item_id, title_override, title_override_kn,
              description, description_kn, sku, status, price_type, price_amount, price_max_amount, price_unit,
              price_unit_kn, price_min_hours, mrp_amount, price_confirmed_at, stock_status, stock_quantity,
              stock_confirmed_at, service_details_confirmed_at, attributes, batches, valid_until, created_by,
              updated_by)
            VALUES (@OfferId, @BusinessId, @BranchId, @CatalogItemId, @TitleOverride, @TitleOverrideKn, @Description,
              @DescriptionKn, @Sku, '{OfferStatuses.Draft}', @priceType, @amount, @maxAmount, @unit, @unitKn,
              @minHours, @mrp, @priceConfirmedAt, @StockStatus, @StockQuantity, @stockConfirmedAt,
              @serviceConfirmedAt, @AttributesJson::jsonb, @BatchesJson::jsonb, @ValidUntil, @caller, @caller)
            """, ParametersOf(write, ids, values, confirmations), write.Transaction, cancellationToken: ct));

    /// <summary>
    /// A PATCH's one UPDATE: the values, the confirmation times of the facts it states (the others kept), and its
    /// writer (S-6). <c>touch_row</c> moves the version once.
    /// </summary>
    public static Task UpdateAsync(OfferWrite write, OfferIds ids, OfferValues values, Confirmations confirmations,
        CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE catalog.offers
            SET catalog_item_id = @CatalogItemId, title_override = @TitleOverride, title_override_kn = @TitleOverrideKn,
                description = @Description, description_kn = @DescriptionKn, sku = @Sku, price_type = @priceType,
                price_amount = @amount, price_max_amount = @maxAmount, price_unit = @unit, price_unit_kn = @unitKn,
                price_min_hours = @minHours, mrp_amount = @mrp,
                price_confirmed_at = coalesce(@priceConfirmedAt, price_confirmed_at),
                stock_status = @StockStatus, stock_quantity = @StockQuantity,
                stock_confirmed_at = coalesce(@stockConfirmedAt, stock_confirmed_at),
                service_details_confirmed_at = coalesce(@serviceConfirmedAt, service_details_confirmed_at),
                attributes = @AttributesJson::jsonb, batches = @BatchesJson::jsonb, valid_until = @ValidUntil,
                updated_by = @caller
            WHERE id = @OfferId
            """, ParametersOf(write, ids, values, confirmations), write.Transaction, cancellationToken: ct));

    /// <summary>
    /// The histories of what the write stated (design §4, §5, §7): the whole price, the stock, the service details,
    /// each with its writer, source MANUAL.
    /// </summary>
    public static async Task RecordAsync(OfferWrite write, OfferIds ids, OfferValues values,
        Confirmations confirmations, CancellationToken ct)
    {
        if (confirmations.PriceChange is { } change)
            await write.Connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO catalog.offer_price_history (id, offer_id, price_type, price_amount, price_max_amount,
                  price_unit, price_unit_kn, change_kind, actor_user_id, source, occurred_at)
                VALUES (@historyId, @OfferId, @priceType, @amount, @maxAmount, @unit, @unitKn, @change, @caller,
                  '{CatalogSources.Manual}', @now)
                """, new
            {
                historyId = ids.NewHistoryId(), ids.OfferId, priceType = values.Price.Type,
                amount = values.Price.Amount,
                maxAmount = values.Price.MaxAmount, unit = values.Price.Unit, unitKn = values.Price.UnitKn, change,
                caller = write.Caller, now = write.Now
            }, write.Transaction, cancellationToken: ct));
        if (confirmations.StatesStock)
            await write.Connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO catalog.offer_stock_confirmations (id, offer_id, branch_id, stock_status, stock_quantity,
                  actor_user_id, source, confirmed_at)
                VALUES (@historyId, @OfferId, @BranchId, @StockStatus, @StockQuantity, @caller,
                  '{CatalogSources.Manual}', @now)
                """, new
            {
                historyId = ids.NewHistoryId(), ids.OfferId, ids.BranchId, values.StockStatus, values.StockQuantity,
                caller = write.Caller, now = write.Now
            }, write.Transaction, cancellationToken: ct));
        if (confirmations.StatesServiceDetails)
            await write.Connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO catalog.offer_service_confirmations (id, offer_id, branch_id, actor_user_id, source,
                  confirmed_at)
                VALUES (@historyId, @OfferId, @BranchId, @caller, '{CatalogSources.Manual}', @now)
                """, new
            {
                historyId = ids.NewHistoryId(), ids.OfferId, ids.BranchId, caller = write.Caller,
                now = write.Now
            }, write.Transaction, cancellationToken: ct));
    }

    private static object ParametersOf(OfferWrite write, OfferIds ids, OfferValues values,
        Confirmations confirmations) => new
        {
            ids.OfferId, ids.BusinessId, ids.BranchId, values.CatalogItemId, values.TitleOverride,
            values.TitleOverrideKn, values.Description, values.DescriptionKn, values.Sku, priceType = values.Price.Type,
            amount = values.Price.Amount, maxAmount = values.Price.MaxAmount, unit = values.Price.Unit,
            unitKn = values.Price.UnitKn, minHours = (short?)values.Price.MinHours, mrp = values.Price.Mrp,
            priceConfirmedAt = confirmations.PriceChange is null ? (DateTimeOffset?)null : write.Now,
            values.StockStatus, values.StockQuantity,
            stockConfirmedAt = confirmations.StatesStock ? write.Now : (DateTimeOffset?)null,
            serviceConfirmedAt = confirmations.StatesServiceDetails ? write.Now : (DateTimeOffset?)null,
            values.AttributesJson, values.BatchesJson, values.ValidUntil, caller = write.Caller
        };
}

/// <summary>
/// The ids of an offer write: the offer's, its branch's and business's (from the branch row, S-1), and new history ids.
/// </summary>
public sealed record OfferIds(Guid OfferId, Guid BranchId, Guid BusinessId, Func<Guid> NewHistoryId);
