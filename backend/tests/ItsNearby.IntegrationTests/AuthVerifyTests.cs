using System.Net;
using System.Net.Http.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>API-10.3: OTP verify and sign-in, with the abuse cases from T-01/T-02 (ID-02, DB-01.1).</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthVerifyTests(PostgresFixture database)
{
    [Fact]
    public async Task The_right_code_signs_in_a_new_user_and_then_the_same_user_again()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();

        var first = await host.SignInAsync(phone);
        var second = await host.SignInAsync(phone);

        Assert.True(first.GetProperty("isNewUser").GetBoolean());
        Assert.False(second.GetProperty("isNewUser").GetBoolean());
        var user = first.GetProperty("user");
        Assert.Equal(user.GetProperty("id").GetGuid(), second.GetProperty("user").GetProperty("id").GetGuid());
        Assert.Equal($"+91XXXXXX{phone[^4..]}", user.GetProperty("phoneMasked").GetString());
        Assert.Equal("en", user.GetProperty("preferredLocale").GetString());
        Assert.False(user.GetProperty("hasProviderAccess").GetBoolean());
        Assert.Equal(host.Clock.UtcNow.AddMinutes(15), first.GetProperty("accessExpiresAt").GetDateTimeOffset());
        Assert.Equal(host.Clock.UtcNow.AddDays(30), first.GetProperty("refreshExpiresAt").GetDateTimeOffset());
        Assert.NotEqual(first.GetProperty("refreshToken").GetString(), second.GetProperty("refreshToken").GetString());
    }

    [Fact]
    public async Task Sign_in_never_returns_the_full_phone_number()
    {
        // ARC-02.5: no phone_e164 in responses; only the masked form.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();

        var body = await host.SignInAsync(phone);

        Assert.DoesNotContain(phone[3..], body.GetRawText());
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        // DB-01.1 replay: verify flips PENDING → VERIFIED atomically.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var code = host.LatestCodeFor(phone);
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, code)).StatusCode);

        var replay = await host.VerifyAsync(challengeId, code);

        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("otp_already_used", await AuthTestHost.ErrorCodeOf(replay));
    }

    [Fact]
    public async Task Concurrent_verifies_of_one_code_sign_in_only_once()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var code = host.LatestCodeFor(phone);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => host.VerifyAsync(challengeId, code)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_challenge_even_for_the_right_code()
    {
        // DB-01.1 max 5 attempts (brute force); then 429 with Retry-After.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var rightCode = host.LatestCodeFor(phone);
        var wrongCode = rightCode == "000000" ? "111111" : "000000";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrong = await host.VerifyAsync(challengeId, wrongCode);
            Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(wrong));
        }

        var locked = await host.VerifyAsync(challengeId, rightCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.Equal(300, AuthTestHost.RetryAfterSecondsOf(locked));
    }

    [Fact]
    public async Task An_expired_code_is_refused_and_stays_expired()
    {
        // DB-01.1 TTL 5 min
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var code = host.LatestCodeFor(phone);
        host.Clock.Advance(TimeSpan.FromMinutes(5));

        var expired = await host.VerifyAsync(challengeId, code);
        var stillExpired = await host.VerifyAsync(challengeId, code);

        Assert.Equal("otp_expired", await AuthTestHost.ErrorCodeOf(expired));
        Assert.Equal("otp_expired", await AuthTestHost.ErrorCodeOf(stillExpired));
    }

    [Fact]
    public async Task Unknown_challenges_and_wrong_codes_look_the_same()
    {
        // ID-02 enumeration: same status, code and message.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var wrongCode = host.LatestCodeFor(phone) == "000000" ? "111111" : "000000";

        var unknown = await AuthTestHost.ReadJsonAsync(await host.VerifyAsync(Guid.CreateVersion7(), wrongCode));
        var wrong = await AuthTestHost.ReadJsonAsync(await host.VerifyAsync(challengeId, wrongCode));

        Assert.Equal(wrong.GetProperty("code").GetString(), unknown.GetProperty("code").GetString());
        Assert.Equal(wrong.GetProperty("detail").GetString(), unknown.GetProperty("detail").GetString());
        Assert.Equal(401, unknown.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task A_challenge_whose_send_failed_cannot_be_verified()
    {
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: new FailingOtpSender()));
        var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var challengeId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM identity.otp_challenges WHERE status = 'SEND_FAILED' ORDER BY created_at DESC LIMIT 1");

        var verify = await host.VerifyAsync(challengeId, "123456");

        Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(verify));
    }

    [Fact]
    public async Task A_step_up_challenge_cannot_be_used_to_sign_in()
    {
        // Purposes are not interchangeable (API-10.6 step-up arrives in ST-012).
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE identity.otp_challenges SET purpose = 'STEP_UP' WHERE id = @challengeId",
            new { challengeId });

        var verify = await host.VerifyAsync(challengeId, host.LatestCodeFor(phone));

        Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(verify));
    }

    [Fact]
    public async Task A_suspended_user_cannot_sign_in()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        await host.SignInAsync(phone);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE identity.users SET status = 'SUSPENDED' WHERE phone_e164 = @phone",
            new { phone });
        var challengeId = await host.StartChallengeAsync(phone);

        var verify = await host.VerifyAsync(challengeId, host.LatestCodeFor(phone));

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
        Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(verify));
    }

    [Fact]
    public async Task The_session_records_the_device_header_and_a_hashed_ip_never_the_raw_ip()
    {
        // DB-01.1 / ARC-09.1: device id from X-Device-Id when the body has none; the IP is stored only hashed.
        var clientIp = IPAddress.Parse("203.0.113.42");
        await using var host = new AuthTestHost(database, new TestHostOverrides(ClientIpAddress: clientIp));
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/otp/verify")
        {
            Content = JsonContent.Create(new { challengeId, code = host.LatestCodeFor(phone), clientType = "WEB" })
        };
        request.Headers.Add("X-Device-Id", "browser-anon-id");

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var session = await connection.QuerySingleAsync<(string DeviceId, byte[] IpHash, string ClientType)>("""
            SELECT s.device_id, s.ip_hash, s.client_type FROM identity.sessions s
            JOIN identity.users u ON u.id = s.user_id WHERE u.phone_e164 = @phone
            """, new { phone });
        Assert.Equal(("browser-anon-id", "WEB"), (session.DeviceId, session.ClientType));
        Assert.Equal(32, session.IpHash.Length);
        Assert.DoesNotContain("203.0.113.42", System.Text.Encoding.UTF8.GetString(session.IpHash));
    }

    [Theory]
    [InlineData(false, null, "ANDROID")]
    [InlineData(false, "12345", "ANDROID")]
    [InlineData(false, "12345a", "ANDROID")]
    [InlineData(false, "123456\n", "ANDROID")]
    [InlineData(false, "೧೨೩೪೫೬", "ANDROID")] // 123456 in Kannada digits
    [InlineData(false, "123456", "DESKTOP")]
    [InlineData(false, "123456", null)]
    [InlineData(true, "123456", "ANDROID")]
    public async Task Invalid_verify_requests_are_rejected(bool isChallengeIdMissing, string? code, string? clientType)
    {
        await using var host = new AuthTestHost(database);
        Guid? challengeId = isChallengeIdMissing ? null : Guid.CreateVersion7();

        var response = await host.Client.PostAsync("/v1/auth/otp/verify",
            JsonContent.Create(new { challengeId, code, clientType }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
    }
}
