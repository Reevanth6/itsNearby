using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>API-10.4 refresh rotation and API-10.5 logout (ID-X1, DB-01.2, T-02 session theft).</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthSessionTests(PostgresFixture database)
{
    private static readonly Dictionary<string, string?> CapOf40Days = new()
    {
        ["Identity:Sessions:RefreshAbsoluteDays"] = "40"
    };

    [Fact]
    public async Task A_refresh_rotates_both_tokens_and_keeps_the_user()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var refreshed = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(signedIn));

        Assert.NotEqual(AuthTestHost.RefreshTokenOf(signedIn), AuthTestHost.RefreshTokenOf(refreshed));
        Assert.NotEqual(AuthTestHost.AccessTokenOf(signedIn), AuthTestHost.AccessTokenOf(refreshed));
        Assert.False(refreshed.GetProperty("isNewUser").GetBoolean());
        Assert.Equal(UserIdOf(signedIn), UserIdOf(refreshed));
        await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(refreshed));
    }

    [Fact]
    public async Task Reusing_a_rotated_refresh_token_revokes_the_whole_family()
    {
        // DB-01.2 / T-02: the old token reappearing means theft; every session in the family ends.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var refreshed = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(signedIn));

        var reuse = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));
        var newestAfterReuse = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(refreshed));

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("unauthenticated", await AuthTestHost.ErrorCodeOf(reuse));
        Assert.Equal(HttpStatusCode.Unauthorized, newestAfterReuse.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var reuseRevocations = await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.sessions WHERE user_id = @userId AND revoke_reason = 'REFRESH_REUSE'",
            new { userId = UserIdOf(signedIn) });
        Assert.Equal(1, reuseRevocations);
    }

    [Fact]
    public async Task A_refresh_token_expires_after_30_days_without_use()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        host.Clock.Advance(TimeSpan.FromDays(30));

        var response = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sliding_refreshes_stop_at_90_days_from_sign_in()
    {
        // ID-X1: 30 days sliding, 90 days absolute.
        await using var host = new AuthTestHost(database);
        var refreshToken = AuthTestHost.RefreshTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var signedInAt = host.Clock.UtcNow;
        for (var refresh = 0; refresh < 3; refresh++)
        {
            host.Clock.Advance(TimeSpan.FromDays(29));
            refreshToken = AuthTestHost.RefreshTokenOf(await RefreshOkAsync(host, refreshToken));
        }

        var last = await RefreshOkAsync(host, refreshToken, advanceDays: 2); // day 89
        AssertRefreshExpiresAt(signedInAt.AddDays(90), last);
        host.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(last))).StatusCode);
    }

    [Fact]
    public async Task A_shorter_absolute_lifetime_applies_to_sessions_started_before_the_change()
    {
        // The 90-day cap is re-checked on refresh, so lowering it in config takes effect for existing families.
        var clock = new TestClock();
        string refreshToken;
        await using (var host = new AuthTestHost(database, new TestHostOverrides(Clock: clock)))
            refreshToken = AuthTestHost.RefreshTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        clock.Advance(TimeSpan.FromDays(25));
        await using var shorterHost = new AuthTestHost(database, new TestHostOverrides(Clock: clock),
            new Dictionary<string, string?>
            {
                ["Identity:Sessions:RefreshSlidingDays"] = "10",
                ["Identity:Sessions:RefreshAbsoluteDays"] = "20"
            });

        var response = await shorterHost.RefreshAsync(refreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_family_stored_without_its_start_is_capped_from_its_oldest_row()
    {
        // BUG-014, ARC-08.4: the release before migration 0028 writes no family_started_at.
        await using var host = new AuthTestHost(database, settings: CapOf40Days);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var signedInAt = host.Clock.UtcNow;
        var refreshed = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(signedIn), advanceDays: 10);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var changedRows = await connection.ExecuteAsync(
            "UPDATE identity.sessions SET family_started_at = NULL WHERE user_id = @userId",
            new { userId = UserIdOf(signedIn) });

        var last = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(refreshed), advanceDays: 20);

        Assert.Equal(2, changedRows);
        AssertRefreshExpiresAt(signedInAt.AddDays(40), last);
    }

    [Fact]
    public async Task A_refresh_by_the_previous_release_does_not_move_the_cap()
    {
        // BUG-014, ARC-08.4: during a rolling deploy it adds a row without family_started_at to a family that has one,
        // and the purge may have taken the sign-in's own row by then.
        await using var host = new AuthTestHost(database, settings: CapOf40Days);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var signedInAt = host.Clock.UtcNow;
        var refreshed = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(signedIn), advanceDays: 5);
        var newest = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(refreshed), advanceDays: 5);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var changedRows = await connection.ExecuteAsync("""
            DELETE FROM identity.sessions WHERE user_id = @userId AND created_at = family_started_at;
            UPDATE identity.sessions SET family_started_at = NULL WHERE user_id = @userId AND revoked_at IS NULL;
            """, new { userId = UserIdOf(signedIn) });

        var last = await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(newest), advanceDays: 20);

        Assert.Equal(2, changedRows); // one deleted, one emptied
        AssertRefreshExpiresAt(signedInAt.AddDays(40), last);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public async Task Missing_or_unknown_refresh_tokens_are_refused(string? refreshToken)
    {
        await using var host = new AuthTestHost(database);

        var response = await host.RefreshAsync(refreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_suspended_user_cannot_refresh()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE identity.users SET status = 'SUSPENDED' WHERE phone_e164 = @phone",
            new { phone });

        var response = await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logout_ends_this_session_and_its_refresh_token(bool isBodySent)
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var thisDevice = await host.SignInAsync(phone);
        var otherDevice = await host.SignInAsync(phone);

        var logout = await host.LogoutAsync(AuthTestHost.AccessTokenOf(thisDevice),
            isBodySent ? new { allDevices = false } : null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(thisDevice))).StatusCode);
        await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(otherDevice));
    }

    [Fact]
    public async Task Logout_from_all_devices_ends_every_session()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var thisDevice = await host.SignInAsync(phone);
        var otherDevice = await host.SignInAsync(phone);

        var logout = await host.LogoutAsync(AuthTestHost.AccessTokenOf(thisDevice), new { allDevices = true });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(otherDevice))).StatusCode);
    }

    [Fact]
    public async Task A_session_already_ended_cannot_sign_the_other_devices_out()
    {
        // Security scan 2026-12-26: an access token outlives its session by up to 15 minutes. Whoever holds the
        // token of a session the person removed must not end the sessions they kept.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var endedDevice = await host.SignInAsync(phone);
        var keptDevice = await host.SignInAsync(phone);
        var endedToken = AuthTestHost.AccessTokenOf(endedDevice);
        await host.LogoutAsync(endedToken, null);

        var everyDevice = await host.LogoutAsync(endedToken, new { allDevices = true });
        var itself = await host.LogoutAsync(endedToken, null);

        Assert.Equal(HttpStatusCode.Unauthorized, everyDevice.StatusCode);
        Assert.Equal("unauthenticated", await AuthTestHost.ErrorCodeOf(everyDevice));
        // Ending its own ended session again is still a quiet success, and neither call touched the other device.
        Assert.Equal(HttpStatusCode.NoContent, itself.StatusCode);
        await RefreshOkAsync(host, AuthTestHost.RefreshTokenOf(keptDevice));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not.a.jwt")]
    public async Task Logout_needs_a_valid_access_token(string? accessToken)
    {
        await using var host = new AuthTestHost(database);

        var response = await host.LogoutAsync(accessToken, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("unauthenticated", await AuthTestHost.ErrorCodeOf(response));
    }

    private static async Task<JsonElement> RefreshOkAsync(AuthTestHost host, string refreshToken, int advanceDays = 0)
    {
        host.Clock.Advance(TimeSpan.FromDays(advanceDays));
        var response = await host.RefreshAsync(refreshToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    /// <summary>To the millisecond: Postgres keeps microseconds, the clock 100 ns ticks.</summary>
    private static void AssertRefreshExpiresAt(DateTimeOffset expected, JsonElement session)
    {
        var expiresAt = session.GetProperty("refreshExpiresAt").GetDateTimeOffset();
        Assert.True((expected - expiresAt).Duration() < TimeSpan.FromMilliseconds(1), $"{expiresAt}");
    }

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();
}
