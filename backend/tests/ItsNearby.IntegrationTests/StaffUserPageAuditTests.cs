using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Security scan 2026-12-26 (ST-081, API-90.15): whose page an admin read by id leaves a trace, as a look-up by
/// number does. The look-ups themselves are in <see cref="StaffUserApiTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffUserPageAuditTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    [Fact]
    public async Task A_persons_page_read_by_id_is_audited_and_is_no_look_up_by_number()
    {
        // Also when there is no such person. The hour's limit is against trying numbers, so an id doesn't count in
        // it: a limit of 1 lets two reads through.
        await using var host = Host(new Dictionary<string, string?> { ["Identity:StaffUserLookup:PerHour"] = "1" });
        var admin = await new EnforcementSteps(host, Database).AdminAsync();
        var person = await host.SignInAsUserAsync();
        var nobody = Guid.CreateVersion7();

        await OkJsonAsync(host, admin.Token, $"/v1/admin/users/{person.UserId}");
        await OkJsonAsync(host, admin.Token, $"/v1/admin/users/{person.UserId}");
        var missing = await host.SendAsync(HttpMethod.Get, $"/v1/admin/users/{nobody}", admin.Token);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.staff_user_lookups WHERE staff_user_id = @UserId", new { admin.UserId }));
        // Each read is its own transaction, so the time orders them.
        var audits = (await connection.QueryAsync<(string Category, Guid? Target, string Diff)>("""
            SELECT category, target_id, diff::text FROM admin.audit_events
            WHERE action = 'USER_LOOKED_UP' AND actor_id = @UserId ORDER BY occurred_at
            """, new { admin.UserId })).ToList();
        Assert.Equal(
        [
            ("PRIVACY", person.UserId, "{\"kind\": \"BY_ID\"}"), ("PRIVACY", person.UserId, "{\"kind\": \"BY_ID\"}"),
            ("PRIVACY", nobody, "{\"kind\": \"BY_ID\"}")
        ], audits);
    }
}
