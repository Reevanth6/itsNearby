using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>Helpers for race tests that need a lock wait to really happen (CS-48).</summary>
internal static class DatabaseLocks
{
    /// <summary>
    /// True once a backend waits on a lock the given backend holds: the race is then really happening, not just
    /// slow. False after 20 s.
    /// </summary>
    public static async Task<bool> WaitUntilBlockedByAsync(NpgsqlDataSource dataSource, int blockerProcessId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            if (await connection.ExecuteScalarAsync<bool>("""
                    SELECT EXISTS (SELECT 1 FROM pg_stat_activity
                                   WHERE @blockerProcessId = ANY(pg_blocking_pids(pid)))
                    """, new { blockerProcessId }))
                return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
        return false;
    }

    /// <summary>
    /// True once this many backends wait behind the given one, directly or behind another waiter (a second row-lock
    /// waiter is blocked by the first); false after 20 s.
    /// </summary>
    public static async Task<bool> WaitUntilWaitingAsync(NpgsqlDataSource dataSource, int blockerProcessId,
        int waiting)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        for (var deadline = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < deadline;)
        {
            if (await connection.ExecuteScalarAsync<int>(
                    """
                    WITH RECURSIVE waiters(pid) AS (
                      SELECT pid FROM pg_stat_activity WHERE @blockerProcessId = ANY(pg_blocking_pids(pid))
                      UNION
                      SELECT activity.pid FROM pg_stat_activity activity
                      JOIN waiters ON waiters.pid = ANY(pg_blocking_pids(activity.pid)))
                    SELECT count(*) FROM waiters
                    """,
                    new { blockerProcessId }) >= waiting)
                return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
        return false;
    }
}
