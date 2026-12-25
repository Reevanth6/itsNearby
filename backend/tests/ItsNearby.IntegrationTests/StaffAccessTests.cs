using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-020 part 5 (ST-033): minimal staff roles. An admin endpoint answers only a signed-in moderator or platform
/// admin with an ACTIVE <c>identity.role_assignments</c> row (03 §3.1, §4.15 "M/A") who has given the required
/// consents (DEC-006) from a live session; <c>GET /v1/me</c> lists the caller's roles (API-10.7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffAccessTests(PostgresFixture database)
{
    private const string AdminReport = "/v1/admin/search/zero-results";

    [Fact]
    public async Task Only_an_active_moderator_or_platform_admin_reaches_an_admin_endpoint()
    {
        await using var host = Host();
        var member = await SignedInAsync(host);
        var moderator = await SignedInAsync(host, "MODERATOR");
        var platformAdmin = await SignedInAsync(host, "PLATFORM_ADMIN");
        var support = await SignedInAsync(host, "SUPPORT_AGENT");
        var owner = await SignedInAsync(host, "OWNER");

        var guest = await host.Client.GetAsync(AdminReport);

        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        foreach (var notStaff in new[] { member, support, owner })
        {
            var refused = await GetReportAsync(host, notStaff);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(refused));
        }
        Assert.Equal(HttpStatusCode.OK, (await GetReportAsync(host, moderator)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetReportAsync(host, platformAdmin)).StatusCode);
    }

    [Fact]
    public async Task A_revoked_or_suspended_role_no_longer_reaches_an_admin_endpoint()
    {
        // The role is read on every request: revoking it needs no new sign-in (ops SQL step until ST-102).
        await using var host = Host();
        var revoked = await SignedInAsync(host, "MODERATOR");
        var suspended = await SignedInAsync(host, "PLATFORM_ADMIN");
        Assert.Equal(HttpStatusCode.OK, (await GetReportAsync(host, revoked)).StatusCode);

        await SetRoleStatusAsync(revoked, "REVOKED");
        await SetRoleStatusAsync(suspended, "SUSPENDED");

        Assert.Equal(HttpStatusCode.Forbidden, (await GetReportAsync(host, revoked)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetReportAsync(host, suspended)).StatusCode);
    }

    [Fact]
    public async Task A_moderator_without_the_required_consents_is_asked_for_them_first()
    {
        // DEC-006: staff are users too; the consent screen comes before the admin console.
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await GrantAsync(UserIdOf(signedIn), "MODERATOR");

        var refused = await host.SendSignedInAsync(HttpMethod.Get, AdminReport, AuthTestHost.AccessTokenOf(signedIn));

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("consent_required", await AuthTestHost.ErrorCodeOf(refused));
    }

    [Fact]
    public async Task A_logged_out_access_token_is_refused_by_gated_and_admin_endpoints()
    {
        // ID-05.1: the JWT outlives logout or an account deletion request by up to 15 minutes; the gate re-checks
        // the session, so the token stops working at once.
        await using var host = Host();
        var moderator = await SignedInAsync(host, "MODERATOR");
        await host.LogoutAsync(moderator.Token, null);

        var history = await host.SendSignedInAsync(HttpMethod.Get, "/v1/me/search-history", moderator.Token);
        var report = await GetReportAsync(host, moderator);

        Assert.Equal(HttpStatusCode.Unauthorized, history.StatusCode);
        Assert.Equal("unauthenticated", await AuthTestHost.ErrorCodeOf(history));
        Assert.Equal(HttpStatusCode.Unauthorized, report.StatusCode);
        Assert.Equal("unauthenticated", await AuthTestHost.ErrorCodeOf(report));
    }

    [Fact]
    public async Task The_staff_policy_is_checked_over_the_connection_its_caller_holds()
    {
        // DEC-025 item 2, CS-45: here the caller holds the pool's only connection, so a check that asked for one of its
        // own would never get it.
        await using var host = new AuthTestHost(database,
            settings: new Dictionary<string, string?> { ["Database:MaxPoolSize"] = "1" });
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        await GrantAsync(UserIdOf(signedIn), "MODERATOR");
        await StaffFactorSteps.VerifiedAsync(database.DataSource, UserIdOf(signedIn), host.Clock.UtcNow);
        var policy = await host.Services.GetRequiredService<IAuthorizationPolicyProvider>()
            .GetPolicyAsync(StaffAccess.ModeratorOrPlatformAdmin);
        await using var held = await host.Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var result = await host.Services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            AuthTestHost.PrincipalOf(signedIn), new CancellableAuthorization(limit.Token, held), policy!);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Me_lists_the_callers_active_roles_and_provider_access_comes_from_a_business_role()
    {
        // API-10.7 MeDto.roles; hasProviderAccess shows the Provider mode switch (ARC-07.7).
        await using var host = Host();
        var staff = await SignedInAsync(host, "PLATFORM_ADMIN");
        await GrantAsync(staff.UserId, "MODERATOR", status: "REVOKED");
        var businessId = Guid.CreateVersion7();
        var owner = await SignedInAsync(host);
        await GrantAsync(owner.UserId, "OWNER", businessId);

        var staffMe = await MeAsync(host, staff);
        var ownerMe = await MeAsync(host, owner);

        var staffRole = Assert.Single(staffMe.GetProperty("roles").EnumerateArray());
        Assert.Equal("PLATFORM_ADMIN", staffRole.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, staffRole.GetProperty("businessId").ValueKind);
        Assert.Equal(0, staffRole.GetProperty("permissions").GetArrayLength());
        Assert.False(staffMe.GetProperty("hasProviderAccess").GetBoolean());
        var ownerRole = Assert.Single(ownerMe.GetProperty("roles").EnumerateArray());
        Assert.Equal(("OWNER", businessId), (ownerRole.GetProperty("role").GetString(),
            ownerRole.GetProperty("businessId").GetGuid()));
        Assert.True(ownerMe.GetProperty("hasProviderAccess").GetBoolean());
    }

    [Fact]
    public async Task Signing_in_returns_the_users_roles()
    {
        // API-10.2 AuthTokens.user is a MeDto: a returning moderator gets their role with the session.
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var first = await host.SignInAsync(phone);
        await GrantAsync(UserIdOf(first), "MODERATOR");

        var again = await host.SignInAsync(phone);

        Assert.Equal(["MODERATOR"], again.GetProperty("user").GetProperty("roles").EnumerateArray()
            .Select(role => role.GetProperty("role").GetString()));
    }

    /// <summary>Tests here sign in several users from one address, more than a guest's burst allows.</summary>
    private AuthTestHost Host() => new(database,
        settings: new Dictionary<string, string?>
        {
            ["RateLimiting:Guest:BurstRequests"] = "500",
            ["RateLimiting:SignedIn:BurstRequests"] = "500"
        });

    private static Task<HttpResponseMessage> GetReportAsync(AuthTestHost host, Caller caller) =>
        host.SendSignedInAsync(HttpMethod.Get, AdminReport, caller.Token);

    private static async Task<JsonElement> MeAsync(AuthTestHost host, Caller caller)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, "/v1/me", caller.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    /// <summary>A signed-in user with the required consents and, if named, an ACTIVE role and a factor.</summary>
    private async Task<Caller> SignedInAsync(AuthTestHost host, string? role = null)
    {
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        var caller = new Caller(UserIdOf(signedIn), AuthTestHost.AccessTokenOf(signedIn));
        if (role is not null) await GrantAsync(caller.UserId, role, role == "OWNER" ? Guid.CreateVersion7() : null);
        // ST-091: staff have enrolled an authenticator and typed a code on this session.
        if (role is not null)
            await StaffFactorSteps.VerifiedAsync(database.DataSource, caller.UserId, host.Clock.UtcNow);
        return caller;
    }

    /// <summary>The ops SQL step that grants a role until invitations exist (developer notes, ST-102).</summary>
    private async Task GrantAsync(Guid userId, string role, Guid? businessId = null, string status = "ACTIVE")
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, status, granted_reason)
            VALUES (@id, @userId, @role, @businessId, @status, 'integration test')
            """, new { id = Guid.CreateVersion7(), userId, role, businessId, status });
    }

    private async Task SetRoleStatusAsync(Caller caller, string status)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE identity.role_assignments SET status = @status, revoked_at = now() WHERE user_id = @userId",
            new { status, userId = caller.UserId });
    }

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();

    private sealed record Caller(Guid UserId, string Token);
}
