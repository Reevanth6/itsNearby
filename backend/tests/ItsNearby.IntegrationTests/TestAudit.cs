using Dapper;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>The real audit writer (ST-090), for jobs and consumers a test builds by hand, and its rows.</summary>
public static class TestAudit
{
    public static IAuditLog Log { get; } = new AuditLog(new UuidV7Generator());

    /// <summary>"ACTION CATEGORY ACTOR_TYPE" for each row about the target, oldest first.</summary>
    public static async Task<List<string>> RowsAboutAsync(NpgsqlDataSource dataSource, string targetId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>(
            """
            SELECT action || ' ' || category || ' ' || actor_type FROM admin.audit_events
            WHERE target_id = @targetId ORDER BY occurred_at, id
            """, new { targetId = Guid.Parse(targetId) })).ToList();
    }
}
