using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>API-10.1 and API-10.2: OTP challenges, resends and abuse limits (ID-02, DB-01.1, T-01).</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthChallengeTests(PostgresFixture database)
{
    [Fact]
    public async Task A_challenge_is_accepted_with_its_expiry_resend_time_and_masked_phone()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();

        var response = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal($"+91XXXXXX{phone[^4..]}", body.GetProperty("maskedPhone").GetString());
        Assert.Equal(host.Clock.UtcNow.AddMinutes(5), body.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal(host.Clock.UtcNow.AddSeconds(30), body.GetProperty("resendAvailableAt").GetDateTimeOffset());
        Assert.Matches(@"^\d{6}$", host.LatestCodeFor(phone));
    }

    [Fact]
    public async Task Registered_and_unregistered_phones_get_the_same_challenge_answer()
    {
        // AC-ID-02.e, ID-02.4: the challenge must not reveal whether a phone has an account.
        await using var host = new AuthTestHost(database);
        var registeredPhone = AuthTestHost.NewPhone();
        await host.SignInAsync(registeredPhone);
        // If DB-01.1's 30 s gap is extended to new challenges (open, ST-086), the recent sign-in
        // mustn't be what makes the answers differ.
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        var unregisteredPhone = AuthTestHost.NewPhone();

        var registered = await host.RequestChallengeAsync(registeredPhone);
        var unregistered = await host.RequestChallengeAsync(unregisteredPhone);

        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);
        Assert.Equal(registered.StatusCode, unregistered.StatusCode);
        var registeredBody = await AuthTestHost.ReadJsonAsync(registered);
        var unregisteredBody = await AuthTestHost.ReadJsonAsync(unregistered);
        Assert.Equal(registeredBody.EnumerateObject().Select(property => (property.Name, property.Value.ValueKind)),
            unregisteredBody.EnumerateObject().Select(property => (property.Name, property.Value.ValueKind)));
        Assert.Equal(registeredBody.GetProperty("expiresAt").GetDateTimeOffset(),
            unregisteredBody.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal(registeredBody.GetProperty("resendAvailableAt").GetDateTimeOffset(),
            unregisteredBody.GetProperty("resendAvailableAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task The_code_is_stored_only_as_a_keyed_hash()
    {
        // 03 §3.1: code_hash = HMAC-SHA256(code, pepper); the code itself never reaches the database.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var codeHash = await connection.ExecuteScalarAsync<byte[]>(
            "SELECT code_hash FROM identity.otp_challenges WHERE id = @challengeId", new { challengeId });
        Assert.Equal(32, codeHash!.Length);
        Assert.True(host.Services.GetRequiredService<SecretHasher>()
            .OtpCodeMatches(codeHash, challengeId, host.LatestCodeFor(phone)));
    }

    [Fact]
    public async Task A_kannada_challenge_is_sent_in_kannada()
    {
        // D013 bilingual: the code message uses the requested locale.
        var sender = new RecordingLocaleOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));

        var response = await host.Client.PostAsync("/v1/auth/otp/challenges", System.Net.Http.Json.JsonContent.Create(
            new { phone = AuthTestHost.NewPhone(), purpose = "LOGIN", locale = "kn" }));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("kn", sender.LastLocale);
    }

    [Fact]
    public async Task WhatsApp_is_an_accepted_channel()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone(), channel: "WHATSAPP");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Theory]
    [InlineData("+14155550123", "LOGIN", null)]
    [InlineData("9876543210", "LOGIN", null)]
    [InlineData("+919876543210\n", "LOGIN", null)] // BUG-015: the limits counted it as a second phone
    [InlineData("+919876543210", "PHONE_CHANGE", null)]
    [InlineData("+919876543210", null, null)]
    [InlineData("+919876543210", "LOGIN", "EMAIL")]
    public async Task Invalid_challenge_requests_are_rejected(string phone, string? purpose, string? channel)
    {
        await using var host = new AuthTestHost(database);

        var response = await host.Client.PostAsync("/v1/auth/otp/challenges",
            System.Net.Http.Json.JsonContent.Create(new { phone, purpose, channel }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task The_database_refuses_a_second_spelling_of_a_phone()
    {
        // BUG-015, DB-01.1: the send limits count a phone's rows, whichever code path writes them.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(); // never committed

        var refused = await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync("""
            INSERT INTO identity.otp_challenges (id, phone_e164, purpose, code_hash, channel, expires_at)
            VALUES (gen_random_uuid(), @phone, 'LOGIN', '\x00'::bytea, 'SMS', now())
            """, new { phone = $"{AuthTestHost.NewPhone()}\n" }, transaction));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("ck_otp_phone_e164", refused.ConstraintName);
    }

    [Fact]
    public async Task A_phone_gets_at_most_5_challenges_an_hour()
    {
        // DB-01.1 per phone ≤ 5/hour; AC-ID-02.d: the 6th in the hour is 429 with Retry-After
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        for (var request = 0; request < 5; request++)
            Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode);

        var limited = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", await AuthTestHost.ErrorCodeOf(limited));
        Assert.Equal(3600, AuthTestHost.RetryAfterSecondsOf(limited));
        host.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode);
    }

    [Fact]
    public async Task A_phone_gets_at_most_10_challenges_a_day()
    {
        // DB-01.1 per phone ≤ 10/day
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        for (var hour = 0; hour < 2; hour++)
        {
            for (var request = 0; request < 5; request++)
                Assert.Equal(HttpStatusCode.Accepted, (await host.RequestChallengeAsync(phone)).StatusCode);
            host.Clock.Advance(TimeSpan.FromMinutes(61));
        }

        var limited = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal((int)TimeSpan.FromHours(24 - 122 / 60.0).TotalSeconds, AuthTestHost.RetryAfterSecondsOf(limited));
    }

    [Fact]
    public async Task An_ip_address_gets_at_most_20_challenges_an_hour_across_phones()
    {
        // DB-01.1 per IP ≤ 20/hour (SMS pumping from one source, T-01)
        var clientIp = IPAddress.Parse($"198.51.100.{Random.Shared.Next(1, 255)}");
        await using var host = new AuthTestHost(database, new TestHostOverrides(ClientIpAddress: clientIp));
        for (var request = 0; request < 20; request++)
        {
            var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone());
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        var limited = await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task A_device_gets_at_most_10_challenges_an_hour_across_phones()
    {
        // DB-01.1 per device ≤ 10/hour (X-Device-Id, 03 §1.4)
        await using var host = new AuthTestHost(database);
        var deviceId = $"device-{Guid.CreateVersion7()}";
        for (var request = 0; request < 10; request++)
            Assert.Equal(HttpStatusCode.Accepted,
                (await host.RequestChallengeAsync(AuthTestHost.NewPhone(), deviceId)).StatusCode);

        var limited = await host.RequestChallengeAsync(AuthTestHost.NewPhone(), deviceId);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task An_over_long_device_id_is_truncated_not_rejected()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();

        var response = await host.RequestChallengeAsync(phone, new string('d', 300));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var storedLength = await connection.ExecuteScalarAsync<int>(
            "SELECT char_length(device_id) FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
        Assert.Equal(128, storedLength);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_send_returns_503_and_still_counts_against_the_limits(bool doesProviderThrow)
    {
        // ARC-06: provider down → 503 dependency_unavailable; T-01: failed sends are not free retries.
        var sender = new FailingOtpSender(doesProviderThrow ? new HttpRequestException("provider down") : null);
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var phone = AuthTestHost.NewPhone();

        var response = await host.RequestChallengeAsync(phone);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("dependency_unavailable", await AuthTestHost.ErrorCodeOf(response));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var status = await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM identity.otp_challenges WHERE phone_e164 = @phone", new { phone });
        Assert.Equal("SEND_FAILED", status);
    }

    [Fact]
    public async Task A_cancelled_request_is_not_swallowed_as_a_failed_send()
    {
        await using var host = new AuthTestHost(database,
            new TestHostOverrides(OtpSender: new FailingOtpSender(new OperationCanceledException())));
        var dispatch = host.Services.GetRequiredService<OtpDispatch>();
        var message = new OtpMessage(Guid.CreateVersion7(), AuthTestHost.NewPhone(), "123456", "en", "SMS");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatch.SendAsync(message, cancelled.Token));
    }

    [Fact]
    public async Task A_provider_that_does_not_answer_in_time_is_a_failed_send()
    {
        // ARC-06.1: the OTP call times out (Identity:Otp:SendTimeoutSeconds) instead of holding the request.
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: new HangingOtpSender()),
            new Dictionary<string, string?> { ["Identity:Otp:SendTimeoutSeconds"] = "1" });

        var response = await host.RequestChallengeAsync(AuthTestHost.NewPhone());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task A_resend_waits_30_seconds_then_issues_a_new_code()
    {
        // DB-01.1: min 30 s between sends; the new code replaces the old one.
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var challengeId = await host.StartChallengeAsync(phone);
        var firstCode = host.LatestCodeFor(phone);

        var tooSoon = await host.ResendAsync(challengeId);
        Assert.Equal(HttpStatusCode.TooManyRequests, tooSoon.StatusCode);
        Assert.Equal(30, AuthTestHost.RetryAfterSecondsOf(tooSoon));

        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var resent = await host.ResendAsync(challengeId, acceptLanguage: "kn-IN");
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        Assert.Equal(host.Clock.UtcNow.AddSeconds(30),
            (await AuthTestHost.ReadJsonAsync(resent)).GetProperty("resendAvailableAt").GetDateTimeOffset());

        var secondCode = host.LatestCodeFor(phone);
        // Codes are random: a 1-in-a-million repeat makes the old-code check meaningless, so skip it then.
        if (secondCode != firstCode)
            Assert.Equal(HttpStatusCode.Unauthorized, (await host.VerifyAsync(challengeId, firstCode)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.VerifyAsync(challengeId, secondCode)).StatusCode);
    }

    [Fact]
    public async Task A_challenge_can_be_resent_at_most_3_times()
    {
        await using var host = new AuthTestHost(database);
        var challengeId = await host.StartChallengeAsync(AuthTestHost.NewPhone());
        for (var resend = 0; resend < 3; resend++)
        {
            host.Clock.Advance(TimeSpan.FromSeconds(30));
            Assert.Equal(HttpStatusCode.Accepted, (await host.ResendAsync(challengeId)).StatusCode);
        }
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var limited = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(270, AuthTestHost.RetryAfterSecondsOf(limited)); // until the last code expires
    }

    [Fact]
    public async Task Resending_an_unknown_challenge_is_404()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.ResendAsync(Guid.CreateVersion7());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Verified_and_expired_challenges_cannot_be_resent()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var verifiedId = await host.StartChallengeAsync(phone);
        await host.VerifyAsync(verifiedId, host.LatestCodeFor(phone));
        var expiringId = await host.StartChallengeAsync(AuthTestHost.NewPhone());
        host.Clock.Advance(TimeSpan.FromMinutes(5));

        var resendVerified = await host.ResendAsync(verifiedId);
        var resendExpired = await host.ResendAsync(expiringId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resendVerified.StatusCode);
        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(resendExpired));
    }

    [Fact]
    public async Task A_failed_resend_returns_503()
    {
        var sender = new SwitchableOtpSender();
        await using var host = new AuthTestHost(database, new TestHostOverrides(OtpSender: sender));
        var challengeId = await host.StartChallengeAsync(AuthTestHost.NewPhone());
        sender.IsRejecting = true;
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var response = await host.ResendAsync(challengeId);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
