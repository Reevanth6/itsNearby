using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 3, migration 0060 (design §3, §23.4.2): the branch offer reindex row's checks, which hold for a write
/// that skips the job's rules, and the card's price columns on the search documents. Each write is rolled back.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchOfferSchemaTests(PostgresFixture database)
{
    [Theory]
    [InlineData("1, 1, now()", null)]
    [InlineData("3, NULL, NULL", null)]
    [InlineData("0, NULL, NULL", "ck_branch_offer_reindex_requested")]
    [InlineData("2, 3, now()", "ck_branch_offer_reindex_running")]
    [InlineData("2, 0, now()", "ck_branch_offer_reindex_running")]
    [InlineData("2, 1, NULL", "ck_branch_offer_reindex_running")]
    [InlineData("2, NULL, now()", "ck_branch_offer_reindex_running")]
    public async Task A_reindex_row_runs_a_generation_it_was_asked_for_and_says_since_when(string values,
        string? constraint)
    {
        var error = await ErrorOfAsync($"""
            INSERT INTO search.branch_offer_reindex (branch_id, requested_generation, running_generation, running_since)
            VALUES (gen_random_uuid(), {values})
            """);

        Assert.Equal(constraint, error?.ConstraintName);
    }

    [Fact]
    public async Task The_documents_have_the_cards_price_columns_and_no_index_on_them()
    {
        // A-12, A-13: unindexed, so a price or freshness write can stay HOT.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var columns = (await connection.QueryAsync<(string Name, string Type)>("""
            SELECT column_name, data_type FROM information_schema.columns
            WHERE table_schema = 'search' AND table_name = 'search_documents'
              AND column_name IN ('price_max_amount', 'price_unit', 'price_unit_kn', 'price_min_hours')
            ORDER BY column_name
            """)).ToList();
        var indexed = await connection.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM pg_indexes WHERE schemaname = 'search' AND tablename = 'search_documents'
              AND indexdef ~ '(price_max_amount|price_unit|price_min_hours)'
            """);

        Assert.Equal([("price_max_amount", "numeric"), ("price_min_hours", "smallint"), ("price_unit", "text"),
            ("price_unit_kn", "text")], columns);
        Assert.Equal(0, indexed);
    }

    private async Task<PostgresException?> ErrorOfAsync(string sql)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await connection.ExecuteAsync(sql, transaction: transaction);
            return null;
        }
        catch (PostgresException error)
        {
            return error;
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }
}
