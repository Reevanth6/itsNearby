using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.AuthTestHost;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-122 (DEC-109, API-90.15): an account locked because someone else was using it opens only with two proofs of its
/// owner, or as a mistaken lock. After a SIM swap whoever holds the number passes a code or a call.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StolenAccountUnlockTests(PostgresFixture database)
{
    [Fact]
    public async Task A_stolen_account_stays_locked_without_proofs_and_the_code_isnt_spent()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new EnforcementSteps(host, database);
        var (admin, userId) = await LockedAsync(host, steps, "ACCOUNT_COMPROMISED");
        var grant = await steps.GrantAsync(admin);

        var resolved = await steps.SendAsync(admin, $"users/{userId}/unlock", "RESOLVED", grant);
        var oneProof = await steps.SendAsync(admin, $"users/{userId}/unlock", "OWNER_CONFIRMED", grant,
            proofs: ["KNOWN_CONTACT"]);
        Assert.Equal("LOCKED", await StatusAsync(userId));
        var opened = await steps.SendAsync(admin, $"users/{userId}/unlock", "OWNER_CONFIRMED", grant,
            proofs: ["OPERATOR_CONFIRMED", "CLAIM_EVIDENCE", "CLAIM_EVIDENCE"]);

        Assert.Equal(HttpStatusCode.Conflict, resolved.StatusCode);
        Assert.Equal("proofs_required", await ErrorCodeOf(resolved));
        Assert.Equal(HttpStatusCode.BadRequest, oneProof.StatusCode);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Equal("ACTIVE", await StatusAsync(userId));
        // For the next admin and an appeal: which proofs, never a document.
        Assert.Equal(["CLAIM_EVIDENCE", "OPERATOR_CONFIRMED"], await RecordedProofsAsync(userId));
    }

    [Theory]
    [InlineData("ACCOUNT_COMPROMISED", "MISTAKE")]
    [InlineData("FRAUD", "RESOLVED")]
    public async Task A_mistaken_lock_and_any_other_lock_open_without_proofs(string locked, string unlock)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new EnforcementSteps(host, database);
        var (admin, userId) = await LockedAsync(host, steps, locked);

        var opened = await steps.ChangeAsync(admin, "users", userId, "unlock", unlock);

        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Empty(await RecordedProofsAsync(userId));
    }

    [Fact]
    public async Task The_latest_lock_decides_not_an_earlier_one()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new EnforcementSteps(host, database);
        var (admin, userId) = await LockedAsync(host, steps, "ACCOUNT_COMPROMISED");
        await steps.ChangeAsync(admin, "users", userId, "unlock", "MISTAKE");
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK,
            (await steps.ChangeAsync(admin, "users", userId, "lock", "SAFETY")).StatusCode);

        var opened = await steps.ChangeAsync(admin, "users", userId, "unlock", "RESOLVED");

        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
    }

    [Fact]
    public async Task A_lock_without_a_recorded_reason_opens_as_any_other()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new EnforcementSteps(host, database);
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE identity.users SET status = 'LOCKED' WHERE id = @UserId",
                new { person.UserId });

        var opened = await steps.ChangeAsync(admin, "users", person.UserId, "unlock", "OTHER");

        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
    }

    private static async Task<(StaffMember Admin, Guid UserId)> LockedAsync(ProviderApiTestHost host,
        EnforcementSteps steps, string reasonCode)
    {
        var admin = await steps.AdminAsync();
        var person = await host.SignInAsUserAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await steps.ChangeAsync(admin, "users", person.UserId, "lock", reasonCode)).StatusCode);
        return (admin, person.UserId);
    }

    private async Task<string> StatusAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>("SELECT status FROM identity.users WHERE id = @userId",
            new { userId }) ?? "";
    }

    private async Task<string[]> RecordedProofsAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var diff = await connection.ExecuteScalarAsync<string>("""
            SELECT diff::text FROM admin.audit_events WHERE action = 'USER_UNLOCKED' AND target_id = @userId
            ORDER BY occurred_at DESC LIMIT 1
            """, new { userId });
        using var json = JsonDocument.Parse(diff!);
        return json.RootElement.TryGetProperty("proofs", out var proofs) && proofs.ValueKind == JsonValueKind.Array
            ? proofs.EnumerateArray().Select(proof => proof.GetString()!).ToArray()
            : [];
    }
}
