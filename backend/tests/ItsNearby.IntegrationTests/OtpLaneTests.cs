using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Security scan 2026-12-26, SR-01 (01 §1.2, DB-01.1, T-01): anyone may ask for a sign-in code for any number, so a
/// phone's sends and locks are counted in three lanes, each with the whole allowance: codes asked from a session,
/// sign-in codes from a device that has signed in for the phone before, and every other sign-in code. A stranger
/// who knows a number is only ever in the third, and can't keep its owner from signing in or confirming. The limits
/// themselves are in <see cref="AuthAbuseTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OtpLaneTests(PostgresFixture database)
{
    /// <summary>
    /// The owner's device, one for each test: a device's own sends are limited too, whatever the number, and
    /// every other test signs in with the same device.
    /// </summary>
    private readonly string _ownersDevice = $"owner-{Guid.NewGuid():N}";

    private const int SendsPerHour = 5;

    // One test client makes every request within a real-time minute.
    private static readonly Dictionary<string, string?> ManyRequests = new()
    {
        ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "200",
        ["RateLimiting:Guest:BurstRequests"] = "200",
        ["RateLimiting:SignedIn:BurstRequests"] = "200"
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stranger_who_uses_up_a_numbers_sign_in_codes_leaves_its_owners_device_its_own(
        bool hasStrangerADevice)
    {
        await using var host = new AuthTestHost(database, settings: ManyRequests);
        var phone = AuthTestHost.NewPhone();
        var strangersDevice = hasStrangerADevice ? $"stranger-{Guid.NewGuid():N}" : null;
        await SignInOnOwnersDeviceAsync(host, phone); // known from here; that code was the hour's first send
        var strangers = await SendUntilRefusedAsync(host, phone, strangersDevice);

        var owners = await SendUntilRefusedAsync(host, phone, _ownersDevice);
        var strangerAgain = await host.RequestChallengeAsync(phone, strangersDevice);

        // The stranger had what was left of the hour's five, and the owner's device then has five of its own.
        Assert.Equal(SendsPerHour - 1, strangers);
        Assert.Equal(SendsPerHour, owners);
        Assert.Equal(HttpStatusCode.TooManyRequests, strangerAgain.StatusCode);
    }

    [Fact]
    public async Task A_device_is_the_owners_only_for_the_number_it_signed_in_with()
    {
        // The same device id asked for another number is a stranger there.
        await using var host = new AuthTestHost(database, settings: ManyRequests);
        var phone = AuthTestHost.NewPhone();
        var otherPhone = AuthTestHost.NewPhone();
        await SignInOnOwnersDeviceAsync(host, otherPhone);
        var withoutADevice = await SendUntilRefusedAsync(host, phone, deviceId: null);

        var fromAnothersDevice = await host.RequestChallengeAsync(phone, _ownersDevice);

        Assert.Equal(SendsPerHour, withoutADevice);
        Assert.Equal(HttpStatusCode.TooManyRequests, fromAnothersDevice.StatusCode);
    }

    [Fact]
    public async Task Sign_in_codes_used_up_leave_the_owners_session_its_codes_to_confirm_with_and_the_other_way()
    {
        await using var host = new AuthTestHost(database, settings: ManyRequests);
        var phone = AuthTestHost.NewPhone();
        var token = AuthTestHost.AccessTokenOf(await SignInOnOwnersDeviceAsync(host, phone));
        await SendUntilRefusedAsync(host, phone, deviceId: null);
        await SendUntilRefusedAsync(host, phone, _ownersDevice);

        var confirmations = 0;
        while ((await StepUpChallengeAsync(host, phone, token)).StatusCode == HttpStatusCode.Accepted)
            confirmations++;
        var afterAnHour = await RequestAfterAsync(host, TimeSpan.FromHours(1), phone, _ownersDevice);

        // The session's lane has the hour's five too, and filling it takes nothing from a later sign-in.
        Assert.Equal(SendsPerHour, confirmations);
        Assert.Equal(HttpStatusCode.Accepted, afterAnHour.StatusCode);
    }

    [Fact]
    public async Task A_stranger_who_locks_a_number_with_wrong_codes_does_not_lock_its_owners_device()
    {
        // 01 §1.2: three locked challenges in a day block the phone for an hour, in the lane they were asked in.
        await using var host = new AuthTestHost(database, settings: ManyRequests);
        var phone = AuthTestHost.NewPhone();
        await SignInOnOwnersDeviceAsync(host, phone);
        for (var locked = 0; locked < 3; locked++)
        {
            var challengeId = await host.StartChallengeAsync(phone);
            var wrongCode = host.LatestCodeFor(phone) == "000000" ? "111111" : "000000";
            for (var attempt = 0; attempt < 5; attempt++) await host.VerifyAsync(challengeId, wrongCode);
        }

        var stranger = await host.RequestChallengeAsync(phone);
        var owner = await host.RequestChallengeAsync(phone, _ownersDevice);

        Assert.Equal(HttpStatusCode.TooManyRequests, stranger.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, owner.StatusCode);
    }

    [Fact]
    public async Task A_resend_is_counted_in_the_lane_its_challenge_was_asked_in()
    {
        await using var host = new AuthTestHost(database, settings: ManyRequests);
        var phone = AuthTestHost.NewPhone();
        await SignInOnOwnersDeviceAsync(host, phone);
        var owners = await host.RequestChallengeAsync(phone, _ownersDevice);
        var ownersChallenge = (await AuthTestHost.ReadJsonAsync(owners)).GetProperty("challengeId").GetGuid();
        var strangers = await host.RequestChallengeAsync(phone);
        var strangersChallenge = (await AuthTestHost.ReadJsonAsync(strangers)).GetProperty("challengeId").GetGuid();
        await SendUntilRefusedAsync(host, phone, deviceId: null);
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var ownersResend = await host.ResendAsync(ownersChallenge);
        var strangersResend = await host.ResendAsync(strangersChallenge);

        Assert.Equal(HttpStatusCode.Accepted, ownersResend.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, strangersResend.StatusCode);
    }

    [Fact]
    public async Task The_devices_of_an_account_are_read_through_an_index_that_holds_signed_out_sessions_too()
    {
        // Migration 0078: every code request reads them, and ix_sessions_user_active has only the live sessions.
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var definition = await connection.ExecuteScalarAsync<string>(
            "SELECT indexdef FROM pg_indexes WHERE schemaname = 'identity' AND indexname = 'ix_sessions_user_device'");

        Assert.Contains("(user_id, device_id) WHERE (device_id IS NOT NULL)", definition);
    }

    /// <summary>
    /// Signs in on the owner's device. The code is asked for without a device, as a first sign-in's is counted: the
    /// device isn't known yet.
    /// </summary>
    private async Task<JsonElement> SignInOnOwnersDeviceAsync(AuthTestHost host, string phone)
    {
        var challengeId = await host.StartChallengeAsync(phone);
        var response = await host.Client.PostAsJsonAsync("/v1/auth/otp/verify",
            new { challengeId, code = host.LatestCodeFor(phone), deviceId = _ownersDevice, clientType = "ANDROID" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    /// <summary>Asks for sign-in codes until one is refused; how many were sent.</summary>
    private static async Task<int> SendUntilRefusedAsync(AuthTestHost host, string phone, string? deviceId)
    {
        var sent = 0;
        while ((await host.RequestChallengeAsync(phone, deviceId)).StatusCode == HttpStatusCode.Accepted) sent++;
        return sent;
    }

    private static Task<HttpResponseMessage> StepUpChallengeAsync(AuthTestHost host, string phone, string token) =>
        host.SendSignedInAsync(HttpMethod.Post, "/v1/auth/otp/challenges", token,
            new { phone, purpose = "STEP_UP", stepUpPurpose = "DATA_EXPORT" });

    private static Task<HttpResponseMessage> RequestAfterAsync(AuthTestHost host, TimeSpan wait, string phone,
        string deviceId)
    {
        host.Clock.Advance(wait);
        return host.RequestChallengeAsync(phone, deviceId);
    }
}
