using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1, migration 0055: the Catalog tables' constraints, the guarded histories and offer rows (design §3,
/// §23.4.1; S-4, S-7, S-15), and <c>category_profiles.are_batches_allowed</c> (owner Q9, A-15). Every write is in a
/// transaction that is rolled back.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CatalogSchemaTests(PostgresFixture database)
{
    private static readonly Guid Fans = Guid.Parse("0193b000-0000-7000-8000-000000000021");

    /// <summary>An item and an offer of it, inserted in the transaction; returns the offer's id.</summary>
    private static async Task<Guid> OfferAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string offerColumns = "", string offerValues = "")
    {
        var itemId = Guid.CreateVersion7();
        var offerId = Guid.CreateVersion7();
        await connection.ExecuteAsync($"""
            INSERT INTO catalog.catalog_items (id, category_id, kind, canonical_name, identity_key, origin,
              owner_business_id)
            VALUES (@itemId, @Fans, 'PRODUCT', 'Ceiling fan', @key, 'PROVIDER', @business);
            INSERT INTO catalog.offers (id, business_id, branch_id, catalog_item_id, price_type{offerColumns})
            VALUES (@offerId, @business, @branch, @itemId, 'QUOTE'{offerValues});
            """, new
        {
            itemId, offerId, Fans, key = $"name:|ceiling fan|{itemId}", business = Guid.CreateVersion7(),
            branch = Guid.CreateVersion7()
        }, transaction);
        return offerId;
    }

    private static async Task<PostgresException> RefusedAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, string sql, object? parameters = null)
    {
        await connection.ExecuteAsync("SAVEPOINT attempt", transaction: transaction);
        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            connection.ExecuteAsync(sql, parameters, transaction));
        await connection.ExecuteAsync("ROLLBACK TO SAVEPOINT attempt", transaction: transaction);
        return refusal;
    }

    [Theory]
    [InlineData(", price_unit", ", 'kg'", "ck_unit_needs_amount")]
    [InlineData(", price_amount", ", 10", "ck_price_semantics")]
    [InlineData(", price_min_hours", ", 2", "ck_min_hours_hourly")]
    [InlineData(", mrp_amount", ", 5", "ck_mrp")]
    [InlineData(", batches", ", '[1,2,3,4,5,6,7,8,9,10,11]'", "ck_batches_array")]
    [InlineData(", batches", ", '{}'", "ck_batches_array")]
    [InlineData(", attributes", ", '[]'", "ck_offer_attributes_object")]
    public async Task An_offer_s_checks_hold_in_the_table(string columns, string values, string constraint)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => OfferAsync(connection, transaction, columns,
            values));

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refusal.SqlState, refusal.ConstraintName));
    }

    [Fact]
    public async Task The_table_takes_the_approved_unit_rule_and_the_kannada_unit_needs_an_english_one()
    {
        // A-7: 08 G-1's rule in the table (a unit on HOURLY too); owner Q3's "always per hour" is the API's.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var offerId = await OfferAsync(connection, transaction);

        await connection.ExecuteAsync("""
            UPDATE catalog.offers SET price_type = 'HOURLY', price_amount = 400, price_unit = 'session'
            WHERE id = @offerId
            """, new { offerId }, transaction);
        var refusal = await RefusedAsync(connection, transaction,
            "UPDATE catalog.offers SET price_unit = NULL, price_unit_kn = 'ಗಂಟೆ' WHERE id = @offerId", new { offerId });

        Assert.Equal("ck_unit_kn_needs_unit", refusal.ConstraintName);
    }

    [Fact]
    public async Task An_offer_row_is_deleted_only_once_removed_past_the_floor_and_never_suspended()
    {
        // §23.4.1, S-4: the purge's rule, checked on the row itself.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var live = await OfferAsync(connection, transaction);
        var recent = await OfferAsync(connection, transaction, ", status, removed_at",
            ", 'REMOVED', now() - interval '29 days'");
        var suspended = await OfferAsync(connection, transaction, ", status, removed_at, suspended_at",
            ", 'REMOVED', now() - interval '31 days', now() - interval '60 days'");
        var purgeable = await OfferAsync(connection, transaction, ", status, removed_at",
            ", 'REMOVED', now() - interval '31 days'");

        foreach (var offerId in new[] { live, recent, suspended })
            Assert.Contains("only an offer removed", (await RefusedAsync(connection, transaction,
                "DELETE FROM catalog.offers WHERE id = @offerId", new { offerId })).MessageText);
        Assert.Equal(1, await connection.ExecuteAsync("DELETE FROM catalog.offers WHERE id = @purgeable",
            new { purgeable }, transaction));
    }

    [Theory]
    [InlineData("catalog.offer_price_history")]
    [InlineData("catalog.offer_stock_confirmations")]
    [InlineData("catalog.offer_service_confirmations")]
    public async Task A_live_offer_s_history_can_t_be_changed_deleted_or_truncated(string table)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var offerId = await OfferAsync(connection, transaction);
        var historyId = await HistoryAsync(connection, transaction, table, offerId, "now()");

        var update = await RefusedAsync(connection, transaction,
            $"UPDATE {table} SET actor_user_id = @someone WHERE id = @historyId",
            new { historyId, someone = Guid.CreateVersion7() });
        var delete = await RefusedAsync(connection, transaction, $"DELETE FROM {table} WHERE id = @historyId",
            new { historyId });
        var truncate = await RefusedAsync(connection, transaction, $"TRUNCATE {table} CASCADE");

        Assert.All(new[] { update, delete, truncate },
            refusal => Assert.Contains("append-only table", refusal.MessageText));
    }

    [Fact]
    public async Task Confirmations_past_the_history_floor_may_go_and_old_price_history_may_lose_its_actor()
    {
        // S-7 (slice 2's retention): the trigger lets only these through, so no ordinary path can.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var offerId = await OfferAsync(connection, transaction);
        var oldStock = await HistoryAsync(connection, transaction, "catalog.offer_stock_confirmations", offerId,
            "now() - interval '91 days'");
        var oldService = await HistoryAsync(connection, transaction, "catalog.offer_service_confirmations", offerId,
            "now() - interval '91 days'");
        var oldPrice = await HistoryAsync(connection, transaction, "catalog.offer_price_history", offerId,
            "now() - interval '91 days'");
        var youngPrice = await HistoryAsync(connection, transaction, "catalog.offer_price_history", offerId,
            "now() - interval '89 days'");

        Assert.Equal(1, await connection.ExecuteAsync(
            "DELETE FROM catalog.offer_stock_confirmations WHERE id = @oldStock", new { oldStock }, transaction));
        Assert.Equal(1, await connection.ExecuteAsync(
            "DELETE FROM catalog.offer_service_confirmations WHERE id = @oldService", new { oldService }, transaction));
        Assert.Equal(1, await connection.ExecuteAsync(
            "UPDATE catalog.offer_price_history SET actor_user_id = NULL WHERE id = @oldPrice", new { oldPrice },
            transaction));
        await RefusedAsync(connection, transaction,
            "UPDATE catalog.offer_price_history SET actor_user_id = NULL WHERE id = @youngPrice", new { youngPrice });
        await RefusedAsync(connection, transaction, """
            UPDATE catalog.offer_price_history SET actor_user_id = NULL, price_unit = 'kg' WHERE id = @oldPrice
            """, new { oldPrice });
        await RefusedAsync(connection, transaction,
            "DELETE FROM catalog.offer_price_history WHERE id = @oldPrice", new { oldPrice });
    }

    [Fact]
    public async Task A_purged_offer_s_history_goes_first_then_the_offer()
    {
        // §23.4.1: the foreign keys restrict, so the purge deletes the histories before the offer.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var offerId = await OfferAsync(connection, transaction, ", status, removed_at",
            ", 'REMOVED', now() - interval '31 days'");
        await HistoryAsync(connection, transaction, "catalog.offer_price_history", offerId, "now()");

        var refusal = await RefusedAsync(connection, transaction, "DELETE FROM catalog.offers WHERE id = @offerId",
            new { offerId });
        await connection.ExecuteAsync("DELETE FROM catalog.offer_price_history WHERE offer_id = @offerId",
            new { offerId }, transaction);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refusal.SqlState);
        Assert.Equal(1, await connection.ExecuteAsync("DELETE FROM catalog.offers WHERE id = @offerId",
            new { offerId }, transaction));
    }

    [Fact]
    public async Task Classes_take_batches_and_the_platform_default_does_not()
    {
        // Owner Q9, A-15: the default row sets it; each Classes & learning root sets it on; the default stays complete.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var profiles = (await connection.QueryAsync<(bool? Allowed, int Count)>("""
            SELECT profile.are_batches_allowed, count(*)::int FROM taxonomy.category_profiles profile
            JOIN taxonomy.categories category ON category.id = profile.category_id
            WHERE category.cluster = 'CLASSES_LEARNING' AND category.parent_id IS NULL
            GROUP BY profile.are_batches_allowed
            """, transaction: transaction)).ToList();
        var roots = await connection.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM taxonomy.categories WHERE cluster = 'CLASSES_LEARNING' AND parent_id IS NULL
            """, transaction: transaction);
        var platformDefault = await connection.ExecuteScalarAsync<bool>(
            "SELECT are_batches_allowed FROM taxonomy.category_profiles WHERE category_id IS NULL",
            transaction: transaction);
        var refusal = await RefusedAsync(connection, transaction,
            "UPDATE taxonomy.category_profiles SET are_batches_allowed = NULL WHERE category_id IS NULL");

        Assert.Equal([(true, roots)], profiles);
        Assert.True(roots > 0);
        Assert.False(platformDefault);
        Assert.Equal("ck_category_profiles_default_complete", refusal.ConstraintName);
    }

    private static async Task<Guid> HistoryAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string table, Guid offerId, string at)
    {
        var historyId = Guid.CreateVersion7();
        var sql = table switch
        {
            "catalog.offer_price_history" => $"""
                INSERT INTO catalog.offer_price_history (id, offer_id, price_type, change_kind, actor_user_id, source,
                  occurred_at)
                VALUES (@historyId, @offerId, 'QUOTE', 'SET', @actor, 'MANUAL', {at})
                """,
            "catalog.offer_stock_confirmations" => $"""
                INSERT INTO catalog.offer_stock_confirmations (id, offer_id, branch_id, stock_status, actor_user_id,
                  source, confirmed_at)
                VALUES (@historyId, @offerId, @offerId, 'IN_STOCK', @actor, 'MANUAL', {at})
                """,
            _ => $"""
                INSERT INTO catalog.offer_service_confirmations (id, offer_id, branch_id, actor_user_id, source,
                  confirmed_at)
                VALUES (@historyId, @offerId, @offerId, @actor, 'MANUAL', {at})
                """
        };
        await connection.ExecuteAsync(sql, new { historyId, offerId, actor = Guid.CreateVersion7() }, transaction);
        return historyId;
    }
}
