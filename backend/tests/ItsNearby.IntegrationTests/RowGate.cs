using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// A transaction on its own connection that holds rows locked until a race test lets the waiting calls go, so they
/// interleave the same way on every run (CS-48). Disposing releases both, on every path.
/// </summary>
internal sealed class RowGate(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);

    /// <summary>Runs <paramref name="sql"/>, which takes the locks, in a transaction left open.</summary>
    public static async Task<RowGate> HoldAsync(NpgsqlDataSource dataSource, string sql, object parameters)
    {
        var connection = await dataSource.OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(sql, parameters, transaction);
        return new RowGate(connection, transaction);
    }

    /// <summary>More work while the rows are held.</summary>
    public Task ExecuteAsync(string sql, object parameters) => connection.ExecuteAsync(sql, parameters, transaction);

    public Task CommitAsync() => transaction.CommitAsync();

    /// <summary>
    /// Waits until <paramref name="count"/> sessions of this database wait on a lock (tests here run one at a time).
    /// </summary>
    public static async Task WaitUntilBlockedAsync(NpgsqlDataSource dataSource, int count)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        var deadline = DateTime.UtcNow + WaitLimit;
        while (await connection.ExecuteScalarAsync<int>("""
                   SELECT count(*) FROM pg_stat_activity
                   WHERE datname = current_database() AND wait_event_type = 'Lock'
                   """) < count)
        {
            Assert.True(DateTime.UtcNow < deadline, $"Fewer than {count} calls waited on a lock.");
            await Task.Delay(20);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }
}
