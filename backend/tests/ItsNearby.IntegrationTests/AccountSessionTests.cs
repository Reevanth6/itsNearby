using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-011 signed-in devices: API-10.11 GET /v1/me/sessions and DELETE /v1/me/sessions/{id} (ID-X1, T-02: sign a
/// lost device out), API-04.2 (another user's id is 404).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountSessionTests(PostgresFixture database)
{
    [Fact]
    public async Task Each_signed_in_device_is_listed_once_and_keeps_its_id_across_refreshes()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var phoneSession = await host.SignInAsync(phone);
        var laptopSession = await host.SignInAsync(phone);
        var before = await ListAsync(host, laptopSession);
        // Less than the 30 s token clock skew: JWTs are validated against the real clock.
        host.Clock.Advance(TimeSpan.FromSeconds(10));
        var refreshed = await AuthTestHost.ReadJsonAsync(
            await host.RefreshAsync(phoneSession.GetProperty("refreshToken").GetString()));

        var after = await ListAsync(host, refreshed);

        Assert.Equal(2, before.Length);
        Assert.Equal(2, after.Length);
        Assert.Equal(before.Select(Id).Order(), after.Select(Id).Order());
        var current = Assert.Single(after, device => device.GetProperty("current").GetBoolean());
        Assert.Equal(after[0], current); // most recent activity first: the device that just refreshed
        Assert.Equal("ANDROID", current.GetProperty("clientType").GetString());
        Assert.True(before.Single(device => device.GetProperty("current").GetBoolean()).GetProperty("lastSeenAt")
            .GetDateTimeOffset() < current.GetProperty("lastSeenAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Signing_out_another_device_ends_its_refresh_token()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var lostPhone = await host.SignInAsync(phone);
        var laptop = await host.SignInAsync(phone);
        var lostDeviceId = Id((await ListAsync(host, laptop)).Single(device => !device.GetProperty("current").GetBoolean()));

        var response = await SignOutDeviceAsync(host, laptop, lostDeviceId);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.RefreshAsync(lostPhone.GetProperty("refreshToken").GetString())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.SendSignedInAsync(HttpMethod.Get, "/v1/me", AuthTestHost.AccessTokenOf(lostPhone)))
            .StatusCode);
        Assert.Single(await ListAsync(host, laptop));
    }

    [Fact]
    public async Task Signing_out_the_current_device_works_like_logout()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var deviceId = Id(Assert.Single(await ListAsync(host, signedIn)));

        var response = await SignOutDeviceAsync(host, signedIn, deviceId);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ListResponseAsync(host, signedIn)).StatusCode);
    }

    [Fact]
    public async Task Another_users_device_an_unknown_id_and_a_signed_out_device_are_all_404()
    {
        // API-04.2: the same answer whether the id exists for someone else or not at all.
        await using var host = new AuthTestHost(database);
        var victim = await host.SignInAsync(AuthTestHost.NewPhone());
        var attackerPhone = AuthTestHost.NewPhone();
        var attacker = await host.SignInAsync(attackerPhone);
        var attackerOldDevice = await host.SignInAsync(attackerPhone);
        var victimDeviceId = Id(Assert.Single(await ListAsync(host, victim)));
        var oldDeviceId = Id((await ListAsync(host, attackerOldDevice)).Single(d => d.GetProperty("current").GetBoolean()));
        await SignOutDeviceAsync(host, attacker, oldDeviceId);

        var otherUsers = await SignOutDeviceAsync(host, attacker, victimDeviceId);
        var unknown = await SignOutDeviceAsync(host, attacker, Guid.CreateVersion7());
        var alreadySignedOut = await SignOutDeviceAsync(host, attacker, oldDeviceId);

        Assert.All([otherUsers, unknown, alreadySignedOut],
            response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal("not_found", await AuthTestHost.ErrorCodeOf(otherUsers));
        Assert.Single(await ListAsync(host, victim)); // still signed in
    }

    [Fact]
    public async Task A_logged_out_access_token_can_neither_list_nor_sign_out_devices()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var other = await host.SignInAsync(phone);
        var signedIn = await host.SignInAsync(phone);
        var otherDeviceId = Id((await ListAsync(host, signedIn)).Single(d => !d.GetProperty("current").GetBoolean()));
        await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await ListResponseAsync(host, signedIn)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignOutDeviceAsync(host, signedIn, otherDeviceId)).StatusCode);
        Assert.Single(await ListAsync(host, other));
    }

    private static Task<HttpResponseMessage> ListResponseAsync(AuthTestHost host, JsonElement signedIn) =>
        host.SendSignedInAsync(HttpMethod.Get, "/v1/me/sessions", AuthTestHost.AccessTokenOf(signedIn));

    private static async Task<JsonElement[]> ListAsync(AuthTestHost host, JsonElement signedIn)
    {
        var response = await ListResponseAsync(host, signedIn);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToArray();
    }

    private static Task<HttpResponseMessage> SignOutDeviceAsync(AuthTestHost host, JsonElement signedIn,
        Guid deviceId) =>
        host.SendSignedInAsync(HttpMethod.Delete, $"/v1/me/sessions/{deviceId}", AuthTestHost.AccessTokenOf(signedIn));

    private static Guid Id(JsonElement device) => device.GetProperty("id").GetGuid();
}
