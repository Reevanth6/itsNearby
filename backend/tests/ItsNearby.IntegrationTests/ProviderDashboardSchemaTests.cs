using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: migration 0057's checks (design §14; architect F5, F6; security review ST-053 S-6, S-7), which
/// hold even for a write that skips the API's rules.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProviderDashboardSchemaTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    [Theory]
    [InlineData("operational_reason_code = 'BECAUSE'", "ck_business_operational_reason")]
    [InlineData("reopens_on = current_date", "ck_business_reopens_on")]
    [InlineData("operational_status = 'TEMPORARILY_CLOSED', reopens_on = current_date", null)]
    public async Task A_business_holds_a_listed_reason_and_a_reopening_date_only_while_temporarily_closed(
        string change, string? constraint)
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var error = await ErrorOfAsync($"UPDATE provider.businesses SET {change} WHERE id = @id", ready.BusinessId);

        Assert.Equal(constraint, error?.ConstraintName);
    }

    [Theory]
    [InlineData("'EXPIRED'", "ck_live_history_cleared_reason")]
    [InlineData("'REPLACED'", null)]
    [InlineData("'PROVIDER'", null)]
    public async Task A_live_status_leaves_the_current_table_only_replaced_or_cleared(string reason,
        string? constraint)
    {
        var error = await ErrorOfAsync($"""
            INSERT INTO provider.live_status_history (id, branch_id, status, set_by, set_at, expires_at, cleared_reason)
            VALUES (gen_random_uuid(), @id, 'BUSY', @id, now(), now() + interval '1 hour', {reason})
            """, Guid.CreateVersion7());

        Assert.Equal(constraint, error?.ConstraintName);
    }

    [Fact]
    public async Task A_write_count_is_positive_and_belongs_to_a_branch()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        static string Insert(int writes) => $"""
            INSERT INTO provider.live_status_write_counts (branch_id, window_start, writes)
            VALUES (@id, now(), {writes})
            """;

        var zero = await ErrorOfAsync(Insert(0), ready.BranchId);
        var noBranch = await ErrorOfAsync(Insert(1), Guid.CreateVersion7());

        Assert.Equal("ck_live_status_writes_positive", zero?.ConstraintName);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, noBranch?.SqlState);
    }

    /// <summary>The statement's failure, or null when it succeeded (rolled back either way).</summary>
    private async Task<PostgresException?> ErrorOfAsync(string sql, Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await connection.ExecuteAsync(sql, new { id }, transaction);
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
