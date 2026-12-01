using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Dapper;
using ItsNearby.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Abuse and robustness rules from the ST-010 review: sends (not just challenges) are limited, the phone
/// lockout, the verify rate limit, recovery from failed sends, the real client IP behind proxies (01 §1.2,
/// 03 §1.4/§4.3, DB-01.1, T-01).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthAbuseTests(PostgresFixture database)
{
    [Fact]
    public async Task Resends_count_towards_the_hourly_limit_of_5_sends_per_phone()
    {
        // T-01 / ADR-07: a challenge and each of its resends is one SMS.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        for (var resend = 0; resend < 3; resend++)
        {
            host.Clock.Advance(TimeSpan.FromSeconds(30));
            Assert.Equal(HttpStatusCode.Accepted, (await host.ResendAsync(challengeId)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode); // 5th send

        var limited = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        // The hour runs from the first send (T0); resends count toward it, and this refusal comes at T0 + 90 s.
        Assert.Equal(3600 - 90, AuthTestHost.RetryAfterSecondsOf(limited));
    }

    [Fact]
    public async Task A_resend_is_refused_once_the_phone_has_used_its_hourly_sends()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var firstChallengeId = await host.StartChallengeAsync(phone);
        for (var challenge = 0; challenge < 4; challenge++) await host.StartChallengeAsync(phone);
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var resend = await host.ResendAsync(firstChallengeId);

        Assert.Equal(HttpStatusCode.TooManyRequests, resend.StatusCode);
        Assert.True(AuthTestHost.RetryAfterSecondsOf(resend) > 3000);
    }

    [Fact]
    public async Task Three_locked_challenges_in_a_day_block_the_phone_for_an_hour()
    {
        // 01 §1.2 phone lockout. The verify and guest per-IP limits are raised: this test alone makes 21 requests
        // from one test client within a real-time minute.
        await using var host = new AuthTestHost(database, settings: new Dictionary<string, string?>
        {
            ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "100",
            ["RateLimiting:Guest:BurstRequests"] = "100"
        });
        var phone = AuthTestHost.NewPhone();
        for (var lockedChallenge = 0; lockedChallenge < 3; lockedChallenge++)
        {
            host.Clock.Advance(TimeSpan.FromMinutes(2)); // challenges lock at different times; the latest counts
            var challengeId = await host.StartChallengeAsync(phone);
            var wrongCode = host.LatestCodeFor(phone) == "000000" ? "111111" : "000000";
            for (var attempt = 0; attempt < 5; attempt++) await host.VerifyAsync(challengeId, wrongCode);
        }

        var blocked = await host.RequestChallengeAsync(phone);
        host.Clock.Advance(TimeSpan.FromMinutes(59));
        var stillBlocked = await host.RequestChallengeAsync(phone);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        var afterTheBlock = await host.RequestChallengeAsync(phone);

        // Exactly 1 h from the moment the third challenge locked (locked_at).
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal(3600, AuthTestHost.RetryAfterSecondsOf(blocked));
        Assert.Equal(HttpStatusCode.TooManyRequests, stillBlocked.StatusCode);
        Assert.Equal(60, AuthTestHost.RetryAfterSecondsOf(stillBlocked));
        Assert.Equal(HttpStatusCode.Accepted, afterTheBlock.StatusCode);
    }

    [Fact]
    public async Task Verify_is_limited_to_10_requests_a_minute_per_ip()
    {
        // 03 §4.3: OTP verify 10/min per IP (brute force across many challenges).
        await using var host = new AuthTestHost(database);
        for (var request = 0; request < 10; request++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await host.VerifyAsync(Guid.CreateVersion7(), "123456")).StatusCode);

        var limited = await host.VerifyAsync(Guid.CreateVersion7(), "123456");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", await AuthTestHost.ErrorCodeOf(limited));
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task A_challenge_whose_send_failed_can_be_resent_and_then_verified()
    {
        // 01 §1.2: SEND_FAILED → (retry by resend) → SENT.
        var sender = new SwitchableOtpSender { IsRejecting = true };
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        var challengeId = await ChallengeIdForAsync(phone);
        sender.IsRejecting = false;
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var resend = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.Accepted, resend.StatusCode);
        Assert.Equal(OtpStatus.Pending, await StatusOfAsync(challengeId));
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, sender.LatestCodes[phone])).StatusCode);
    }

    [Fact]
    public async Task One_failed_resend_does_not_end_a_working_challenge()
    {
        var sender = new SwitchableOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        sender.IsRejecting = true;
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.ResendAsync(challengeId)).StatusCode);
        sender.IsRejecting = false;
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var retry = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, sender.LatestCodes[phone])).StatusCode);
    }

    [Fact]
    public async Task Two_failed_sends_in_a_row_pause_sending_to_that_phone_for_15_minutes()
    {
        // DEC-005: after 2 consecutive failed sends the user is told to try later; no new code is sent meanwhile.
        var sender = new SwitchableOtpSender { IsRejecting = true };
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        var failedChallengeId = await LatestChallengeIdForAsync(phone);
        sender.IsRejecting = false;

        var paused = await host.RequestChallengeAsync(phone);
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var pausedResend = await host.ResendAsync(failedChallengeId);
        host.Clock.Advance(TimeSpan.FromSeconds(14 * 60 + 30));
        var afterThePause = await host.RequestChallengeAsync(phone);

        // 503 (a provider problem, API-10.1) with Retry-After, so the app can say "SMS isn't working right now".
        Assert.Equal(HttpStatusCode.ServiceUnavailable, paused.StatusCode);
        Assert.Equal("dependency_unavailable", await AuthTestHost.ErrorCodeOf(paused));
        Assert.Equal(900, AuthTestHost.RetryAfterSecondsOf(paused));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pausedResend.StatusCode);
        Assert.Equal(870, AuthTestHost.RetryAfterSecondsOf(pausedResend));
        Assert.Equal(HttpStatusCode.Accepted, afterThePause.StatusCode);
    }

    [Fact]
    public async Task During_a_pause_retry_after_also_covers_a_full_hourly_limit()
    {
        // DEC-005 + DB-01.1: a client that waits Retry-After must not be refused again by another limit.
        var sender = new SwitchableOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        for (var send = 0; send < 5; send++)
        {
            sender.IsRejecting = send >= 3; // 3 good sends, then 2 failures: hourly cap full and the pause active
            await host.RequestChallengeAsync(phone);
            if (send < 4) host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var refused = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        Assert.Equal(56 * 60, AuthTestHost.RetryAfterSecondsOf(refused)); // hourly window, not the 15-min pause
    }

    [Fact]
    public async Task A_single_failed_send_is_503_without_retry_after()
    {
        // DEC-005 contract for ST-013/ST-014: Retry-After on a 503 means "paused"; none means "request a new code".
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: new FailingOtpSender()));

        var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False(response.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task One_failed_send_followed_by_a_good_one_does_not_pause_the_phone()
    {
        // DEC-005: only failures *in a row* pause sending. Each step is a minute apart, so "latest" is well defined.
        var sender = new SwitchableOtpSender { IsRejecting = true };
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        sender.IsRejecting = false;
        Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        sender.IsRejecting = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await host.RequestChallengeAsync(phone)).StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        sender.IsRejecting = false;

        var next = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.Accepted, next.StatusCode);
    }

    [Theory]
    [InlineData(true, "203.0.113.9")]
    [InlineData(false, "10.1.2.3")]
    public async Task Limits_use_the_client_ip_only_when_a_trusted_proxy_forwards_it(bool isProxyTrusted,
        string expectedLimitedIp)
    {
        // 03 §1.4 step 1: behind the load balancer every request comes from the proxy; trust only known CIDRs.
        var settings = isProxyTrusted
            ? new Dictionary<string, string?> { ["Network:TrustedProxies:Networks:0"] = "10.0.0.0/8" }
            : null;
        await using var host = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse("10.1.2.3")), settings);
        var phone = AuthTestHost.NewPhone();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/otp/challenges")
        {
            Content = JsonContent.Create(new { phone, purpose = "LOGIN" })
        };
        request.Headers.Add("X-Forwarded-For", "203.0.113.9");

        Assert.Equal(HttpStatusCode.Accepted, (await host.Client.SendAsync(request)).StatusCode);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var storedIpHash = await connection.ExecuteScalarAsync<byte[]>(
            "SELECT ip_hash FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
        Assert.Equal(host.Services.GetRequiredService<SecretHasher>().HashIp(expectedLimitedIp), storedIpHash);
    }

    [Fact]
    public async Task A_first_sign_in_publishes_user_registered_without_the_phone()
    {
        // EVT-01 via the outbox in the same transaction (ARC-04.1); no PII in the payload (ARC-09.1).
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var userId = (await host.SignInAsync(phone)).GetProperty("user").GetProperty("id").GetGuid();
        await host.SignInAsync(phone);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var events = (await connection.QueryAsync<string>(
            "SELECT payload::text FROM platform.outbox_events WHERE type = 'UserRegistered' AND aggregate_id = @userId",
            new { userId })).ToList();
        var payload = Assert.Single(events);
        Assert.Contains(userId.ToString(), payload);
        Assert.Contains("\"locale\": \"en\"", payload); // camelCase, as named in EVT-01
        Assert.DoesNotContain(phone[3..], payload);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_signed_token_without_the_session_claims_cannot_log_out(bool hasUserClaim)
    {
        await using var host = new AuthTestHost(database);
        var options = host.Services.GetRequiredService<SessionOptions>();
        var tokenWithoutClaims = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity(hasUserClaim
                ? [new Claim(IdentityClaims.UserId, Guid.CreateVersion7().ToString())]
                : [new Claim("role", "nobody")]),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(DatabaseApiFactory.TestSigningKey)),
                SecurityAlgorithms.HmacSha256)
        });

        var response = await host.LogoutAsync(tokenWithoutClaims, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Malformed_json_in_the_logout_body_is_400_not_500()
    {
        // API-10.5, 03 §4.2
        await using var host = new AuthTestHost(database);
        var accessToken = (await host.SignInAsync(AuthTestHost.NewPhone())).GetProperty("accessToken").GetString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout")
        {
            Content = new StringContent("{not json", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task A_json_null_logout_body_means_this_device_only()
    {
        // API-10.5: allDevices is optional and defaults to this session only.
        await using var host = new AuthTestHost(database);
        var accessToken = (await host.SignInAsync(AuthTestHost.NewPhone())).GetProperty("accessToken").GetString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout")
        {
            Content = new StringContent("null", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Timestamps_are_sent_in_utc_with_a_z_suffix()
    {
        // DB-00.2
        await using var host = new AuthTestHost(database);

        var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        var json = await response.Content.ReadAsStringAsync();
        Assert.Matches("\"expiresAt\":\"[0-9T:.-]+Z\"", json);
        Assert.DoesNotContain("+00:00", json);
    }

    [Fact]
    public async Task An_over_long_device_id_in_the_verify_body_is_rejected()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.Client.PostAsync("/v1/auth/otp/verify", JsonContent.Create(new
        {
            challengeId = Guid.CreateVersion7(),
            code = "123456",
            clientType = "WEB",
            deviceId = new string('d', 129)
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<Guid> ChallengeIdForAsync(string phone)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
    }

    private async Task<Guid> LatestChallengeIdForAsync(string phone)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM identity.otp_challenges WHERE phone_e164 = @phone ORDER BY created_at DESC LIMIT 1",
            new { phone });
    }

    private async Task<string?> StatusOfAsync(Guid challengeId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM identity.otp_challenges WHERE id = @challengeId", new { challengeId });
    }
}
