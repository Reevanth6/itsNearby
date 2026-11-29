using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Identity;

public sealed record ChallengeRequest(string? Phone, string? Purpose, string? Channel, string? Locale);

/// <summary>Who is asking: used only for abuse limits, stored as a keyed hash (DB-01.1).</summary>
public sealed record RequestOrigin(string? IpAddress, string? DeviceId, string? UserAgent);

public sealed record ChallengeCreated(Guid ChallengeId, DateTimeOffset ExpiresAt, DateTimeOffset ResendAvailableAt,
    string MaskedPhone);

public sealed record ChallengeResent(DateTimeOffset ResendAvailableAt);

/// <summary>API-10.1 create and API-10.2 resend an OTP challenge (ID-02, DB-01.1, T-01 SMS pumping).</summary>
public sealed class OtpChallengeService(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, OtpDispatch dispatch,
    OtpLimits limits, SecretHasher hasher, OtpOptions options)
{
    // V1 signs in with LOGIN only. TODO(R0, ST-012): STEP_UP challenges for signed-in users (API-10.6).
    private const string LoginPurpose = "LOGIN";
    private static readonly string[] Channels = ["SMS", "WHATSAPP"];

    public async Task<Outcome<ChallengeCreated>> CreateAsync(ChallengeRequest request, RequestOrigin origin,
        CancellationToken ct)
    {
        var validationError = Validate(request);
        if (validationError is not null) return Outcome<ChallengeCreated>.Fail(validationError);
        var phone = request.Phone!;
        var ipHash = origin.IpAddress is null ? null : hasher.HashIp(origin.IpAddress);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await OtpLimits.LockPhoneAsync(connection, transaction, phone, ct);
        var retryAfterSeconds = await limits.SecondsUntilAllowedAsync(connection, transaction,
            new LimitSubjects(phone, ipHash, origin.DeviceId), ct);
        if (retryAfterSeconds > 0) return Outcome<ChallengeCreated>.RateLimited(retryAfterSeconds);

        var now = clock.UtcNow;
        var challenge = new NewChallenge(ids.NewId(), phone, SecretHasher.NewOtpCode(), ChannelOf(request), ipHash,
            origin.DeviceId, now, now.AddSeconds(options.CodeTtlSeconds));
        await InsertAsync(transaction, challenge, ct);
        // Committed before sending: a failed send still counts against the limits (anti-pumping, T-01).
        await transaction.CommitAsync(ct);

        var isSent = await dispatch.SendAsync(connection, new OtpMessage(challenge.Id, phone, challenge.Code,
            LocaleOf(request), challenge.Channel), ct);
        return isSent
            ? Outcome<ChallengeCreated>.Ok(new ChallengeCreated(challenge.Id, challenge.ExpiresAt,
                now.AddSeconds(options.ResendIntervalSeconds), PhoneNumbers.Mask(phone)))
            : Outcome<ChallengeCreated>.Fail(IdentityErrors.SendFailed);
    }

    private Task InsertAsync(NpgsqlTransaction transaction, NewChallenge challenge, CancellationToken ct) =>
        transaction.Connection!.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.otp_challenges
              (id, phone_e164, purpose, code_hash, channel, max_attempts, expires_at, ip_hash, device_id,
               created_at, last_sent_at)
            VALUES (@challengeId, @phone, @purpose, @codeHash, @channel, @maxAttempts, @expiresAt, @ipHash,
                    @deviceId, @now, @now)
            """, new
        {
            challengeId = challenge.Id,
            phone = challenge.Phone,
            purpose = LoginPurpose,
            codeHash = hasher.HashOtpCode(challenge.Id, challenge.Code),
            channel = challenge.Channel,
            maxAttempts = (short)options.MaxVerifyAttempts,
            expiresAt = challenge.ExpiresAt,
            ipHash = challenge.IpHash,
            deviceId = challenge.DeviceId,
            now = challenge.CreatedAt
        }, transaction, cancellationToken: ct));

    private sealed record NewChallenge(Guid Id, string Phone, string Code, string Channel, byte[]? IpHash,
        string? DeviceId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    public async Task<Outcome<ChallengeResent>> ResendAsync(Guid challengeId, string? locale, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var challenge = await connection.QuerySingleOrDefaultAsync<ResendableChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, channel, status, resend_count AS resendCount,
                   expires_at AS expiresAtUtc, last_sent_at AS lastSentAtUtc
            FROM identity.otp_challenges WHERE id = @challengeId FOR UPDATE
            """, new { challengeId }, transaction, cancellationToken: ct));
        var now = clock.UtcNow;
        var refusal = ResendRefusal(challenge, now);
        if (refusal is not null) return refusal;

        var code = SecretHasher.NewOtpCode();
        // A resend issues a new code and a fresh TTL; the old code stops working. Attempts carry over.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET code_hash = @codeHash, resend_count = resend_count + 1, last_sent_at = @now, expires_at = @expiresAt
            WHERE id = @challengeId
            """, new
        {
            challengeId,
            codeHash = hasher.HashOtpCode(challengeId, code),
            now,
            expiresAt = now.AddSeconds(options.CodeTtlSeconds)
        }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);

        var isSent = await dispatch.SendAsync(connection, new OtpMessage(challengeId, challenge!.Phone, code,
            locale is "kn" ? "kn" : "en", challenge.Channel), ct);
        return isSent
            ? Outcome<ChallengeResent>.Ok(new ChallengeResent(now.AddSeconds(options.ResendIntervalSeconds)))
            : Outcome<ChallengeResent>.Fail(IdentityErrors.SendFailed);
    }

    private Outcome<ChallengeResent>? ResendRefusal(ResendableChallenge? challenge, DateTimeOffset now)
    {
        if (challenge is null) return Outcome<ChallengeResent>.Fail(IdentityErrors.ChallengeNotFound);
        if (challenge.Status != "PENDING" || challenge.ExpiresAt <= now)
            return Outcome<ChallengeResent>.Fail(IdentityErrors.ChallengeNotPending);
        if (challenge.ResendCount >= options.MaxResends)
            return Outcome<ChallengeResent>.RateLimited((int)Math.Ceiling((challenge.ExpiresAt - now).TotalSeconds));
        var nextSendAt = challenge.LastSentAt.AddSeconds(options.ResendIntervalSeconds);
        return nextSendAt > now
            ? Outcome<ChallengeResent>.RateLimited((int)Math.Ceiling((nextSendAt - now).TotalSeconds))
            : null;
    }

    private static Error? Validate(ChallengeRequest request)
    {
        if (!PhoneNumbers.IsIndianMobile(request.Phone))
            return IdentityErrors.Validation(
                "phone must be an Indian mobile number in E.164 form, e.g. +919876543210.");
        if (request.Purpose != LoginPurpose)
            return IdentityErrors.Validation("purpose must be LOGIN.");
        if (request.Channel is not null && !Channels.Contains(request.Channel))
            return IdentityErrors.Validation("channel must be SMS or WHATSAPP.");
        return null;
    }

    private static string ChannelOf(ChallengeRequest request) => request.Channel ?? "SMS";

    private static string LocaleOf(ChallengeRequest request) => request.Locale is "kn" ? "kn" : "en";

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record ResendableChallenge(Guid Id, string Phone, string Channel, string Status, short ResendCount,
        DateTime ExpiresAtUtc, DateTime LastSentAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
        public DateTimeOffset LastSentAt => new(LastSentAtUtc, TimeSpan.Zero);
    }
}

public sealed record OtpMessage(Guid ChallengeId, string Phone, string Code, string Locale, string Channel);

/// <summary>Sends the code through the OTP adapter and records the outcome on the challenge (ARC-06).</summary>
public sealed class OtpDispatch(IOtpSender sender, ILogger<OtpDispatch> logger)
{
    public async Task<bool> SendAsync(NpgsqlConnection connection, OtpMessage message, CancellationToken ct)
    {
        SendResult? result = null;
        try
        {
            result = await sender.SendAsync(message.Phone, message.Code, message.Locale,
                Enum.Parse<OtpChannel>(message.Channel, ignoreCase: true), ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Never log the code; the phone only masked (ARC-06.4, ARC-09.1).
            logger.LogWarning(exception, "OTP send failed for {Phone}", PhoneNumbers.Mask(message.Phone));
        }

        var isSent = result is { Accepted: true };
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET provider_message_id = @providerMessageId,
                status = CASE WHEN @isSent THEN status ELSE 'SEND_FAILED' END
            WHERE id = @challengeId
            """, new { providerMessageId = result?.ProviderMessageId, isSent, challengeId = message.ChallengeId },
            cancellationToken: ct));
        return isSent;
    }
}
