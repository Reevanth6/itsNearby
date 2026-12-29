using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-080 (DB-01.2, T-02, CS-46): whatever ends a user's sessions and a refresh at the same moment take turns on the
/// user's row, so the session the refresh is adding ends too. In each test a third connection holds a row until both
/// calls wait on the database, so they interleave the same way on every run.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SessionRaceTests(PostgresFixture database)
{
    private const string HoldUser = "SELECT id FROM identity.users WHERE id = @userId FOR NO KEY UPDATE";

    /// <summary>The live session's row, which a refresh and a sign-out both change.</summary>
    private const string HoldLiveSession =
        "SELECT id FROM identity.sessions WHERE user_id = @userId AND revoked_at IS NULL FOR UPDATE";

    [Fact]
    public async Task A_refresh_waiting_behind_a_lock_of_the_account_adds_no_session_even_after_an_unlock()
    {
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var userId = UserIdOf(signedIn);

        HttpResponseMessage refreshed;
        await using (var gate = await RowGate.HoldAsync(database.DataSource, HoldUser, new { userId }))
        {
            var refreshing = host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 1);
            await gate.ExecuteAsync("""
                UPDATE identity.users SET status = 'LOCKED' WHERE id = @userId;
                UPDATE identity.sessions SET revoked_at = now(), revoke_reason = 'ACCOUNT_LOCKED'
                WHERE user_id = @userId AND revoked_at IS NULL;
                """, new { userId });
            await gate.CommitAsync();
            refreshed = await refreshing;
        }
        await SetStatusAsync(userId, "ACTIVE");

        Assert.Equal(HttpStatusCode.Unauthorized, refreshed.StatusCode);
        Assert.Equal(0, await LiveSessionsAsync(userId));
    }

    [Fact]
    public async Task Logging_out_all_devices_also_ends_the_session_a_refresh_is_adding()
    {
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var userId = UserIdOf(signedIn);

        await using (var gate = await RowGate.HoldAsync(database.DataSource, HoldLiveSession, new { userId }))
        {
            var refreshing = host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 1);
            var loggingOut = host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), new { allDevices = true });
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 2);
            await gate.CommitAsync();
            Assert.Equal(HttpStatusCode.OK, (await refreshing).StatusCode);
            Assert.True((await loggingOut).IsSuccessStatusCode);
        }

        Assert.Equal(0, await LiveSessionsAsync(userId));
    }

    [Fact]
    public async Task Logging_out_also_ends_the_session_this_devices_refresh_is_adding()
    {
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var userId = UserIdOf(signedIn);

        await using (var gate = await RowGate.HoldAsync(database.DataSource, HoldLiveSession, new { userId }))
        {
            var refreshing = host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 1);
            var loggingOut = host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 2);
            await gate.CommitAsync();
            Assert.Equal(HttpStatusCode.OK, (await refreshing).StatusCode);
            Assert.True((await loggingOut).IsSuccessStatusCode);
        }

        Assert.Equal(0, await LiveSessionsAsync(userId));
    }

    [Fact]
    public async Task Signing_another_device_out_also_ends_the_session_its_refresh_is_adding()
    {
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var stolen = await host.SignInAsync(phone);
        var own = await host.SignInAsync(phone);
        var userId = UserIdOf(own);
        var family = await FamilyOfAsync(stolen);

        await using (var gate = await RowGate.HoldAsync(database.DataSource,
                         "SELECT id FROM identity.sessions WHERE refresh_family_id = @family FOR UPDATE",
                         new { family }))
        {
            var refreshing = host.RefreshAsync(AuthTestHost.RefreshTokenOf(stolen));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 1);
            var signingOut = host.SendSignedInAsync(HttpMethod.Delete, $"/v1/me/sessions/{family}",
                AuthTestHost.AccessTokenOf(own));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 2);
            await gate.CommitAsync();
            Assert.Equal(HttpStatusCode.OK, (await refreshing).StatusCode);
            Assert.True((await signingOut).IsSuccessStatusCode);
        }

        // Only the caller's own session is left.
        Assert.Equal(1, await LiveSessionsAsync(userId));
    }

    [Fact]
    public async Task A_replayed_token_also_ends_the_session_the_live_ones_refresh_is_adding()
    {
        // T-02: the replay means theft, so the whole family ends, the row being added included.
        await using var host = Host();
        var first = await host.SignInAsync(AuthTestHost.NewPhone());
        var userId = UserIdOf(first);
        var second = await AuthTestHost.ReadJsonAsync(await host.RefreshAsync(AuthTestHost.RefreshTokenOf(first)));

        await using (var gate = await RowGate.HoldAsync(database.DataSource, HoldLiveSession, new { userId }))
        {
            var refreshing = host.RefreshAsync(AuthTestHost.RefreshTokenOf(second));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 1);
            var replaying = host.RefreshAsync(AuthTestHost.RefreshTokenOf(first));
            await RowGate.WaitUntilBlockedAsync(database.DataSource, 2);
            await gate.CommitAsync();
            Assert.Equal(HttpStatusCode.OK, (await refreshing).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await replaying).StatusCode);
        }

        Assert.Equal(0, await LiveSessionsAsync(userId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_token_from_before_the_last_refresh_still_signs_its_device_out(bool isAllDevices)
    {
        // A sign-out that waited for a refresh comes with the token of the session the refresh has just ended.
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));

        var answer = await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), new { allDevices = isAllDevices });

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal(0, await LiveSessionsAsync(UserIdOf(signedIn)));
    }

    [Fact]
    public async Task A_token_from_before_the_last_refresh_still_signs_another_device_out()
    {
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var stolen = await host.SignInAsync(phone);
        var own = await host.SignInAsync(phone);
        await host.RefreshAsync(AuthTestHost.RefreshTokenOf(own));

        var answer = await host.SendSignedInAsync(HttpMethod.Delete,
            $"/v1/me/sessions/{await FamilyOfAsync(stolen)}", AuthTestHost.AccessTokenOf(own));

        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Equal(1, await LiveSessionsAsync(UserIdOf(own)));
    }

    [Fact]
    public async Task An_account_that_is_not_active_signs_no_device_out()
    {
        await using var host = Host();
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await SetStatusAsync(UserIdOf(signedIn), "SUSPENDED");

        var answer = await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), new { allDevices = true });

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
    }

    [Fact]
    public async Task Signing_this_device_out_leaves_the_others_signed_in()
    {
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var other = await host.SignInAsync(phone);
        var own = await host.SignInAsync(phone);

        await host.LogoutAsync(AuthTestHost.AccessTokenOf(own), null);

        Assert.Equal(1, await LiveSessionsAsync(UserIdOf(own)));
        Assert.Equal(HttpStatusCode.OK, (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(other))).StatusCode);
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["RateLimiting:Guest:BurstRequests"] = "500", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "500"
    });

    private static Guid UserIdOf(JsonElement signedIn) => StaffFactorSteps.UserIdOf(signedIn);

    private async Task<Guid> FamilyOfAsync(JsonElement signedIn)
    {
        var sessionId = Guid.Parse(AuthTestHost.PrincipalOf(signedIn).FindFirst("sid")!.Value);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT refresh_family_id FROM identity.sessions WHERE id = @sessionId", new { sessionId });
    }

    private async Task SetStatusAsync(Guid userId, string status)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE identity.users SET status = @status WHERE id = @userId",
            new { userId, status });
    }

    private async Task<int> LiveSessionsAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.sessions WHERE user_id = @userId AND revoked_at IS NULL", new { userId });
    }
}
