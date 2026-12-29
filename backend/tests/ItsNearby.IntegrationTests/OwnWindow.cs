using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// A freshness window of a category's own (01 §5.4), until it is disposed: no category has one since DEC-072, but each
/// may. Made before the test's API starts, which then keeps what it read for <c>Taxonomy:CacheSeconds</c> (5 minutes).
/// </summary>
internal sealed class OwnWindow(PostgresFixture database, Guid id) : IAsyncDisposable
{
    public static async Task<OwnWindow> OfAsync(PostgresFixture database, string categoryId, string field,
        TimeSpan freshFor)
    {
        var id = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO taxonomy.freshness_policies
              (id, category_id, field, fresh_for, reminder_after, hide_claim_after)
            VALUES (@id, @categoryId::uuid, @field, @freshFor, @freshFor, 2 * @freshFor)
            """, new { id, categoryId, field, freshFor });
        return new OwnWindow(database, id);
    }

    public async ValueTask DisposeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("DELETE FROM taxonomy.freshness_policies WHERE id = @id", new { id });
    }
}
