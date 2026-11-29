using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.1 create and API-10.2 resend an OTP challenge (ID-02, 01 §1.2, DB-01.1, T-01 SMS pumping).
/// Every send (a new challenge or a resend) is checked against the same limits under the same locks, then
/// committed before the provider call, so a failed send still counts and no connection waits on the provider.
/// </summary>
public sealed class OtpChallengeService(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, OtpDispatch dispatch,
    OtpLimits limits, SecretHasher hasher, OtpOptions options)
{
    public async Task<Outcome<ChallengeCreated>> CreateAsync(ChallengeRequest request, RequestOrigin origin,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<ChallengeCreated>();
        var valid = validation.Value;
        var now = clock.UtcNow;
        var challenge = new NewChallenge(ids.NewId(), valid.Phone, SecretHasher.NewOtpCode(), valid.Channel,
            origin.IpAddress is null ? null : hasher.HashIp(origin.IpAddress), origin.DeviceId, now,
            now.AddSeconds(options.CodeTtlSeconds));

        await using (var connection = await database.OpenAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            var scope = new DbScope(connection, transaction);
            var subjects = new LimitSubjects(challenge.Phone, challenge.IpHash, challenge.DeviceId);
            await OtpLimits.LockAsync(scope, subjects, ct);
            var retryAfterSeconds = await limits.SecondsUntilAllowedAsync(scope, subjects, ct);
            if (retryAfterSeconds > 0) return Outcome<ChallengeCreated>.RateLimited(retryAfterSeconds);
            await InsertAsync(scope, challenge, ct);
            await transaction.CommitAsync(ct);
        }

        var isSent = await dispatch.SendAsync(new OtpMessage(challenge.Id, challenge.Phone, challenge.Code,
            valid.Locale, challenge.Channel), ct);
        return isSent
            ? Outcome<ChallengeCreated>.Ok(new ChallengeCreated(challenge.Id, challenge.ExpiresAt,
                now.AddSeconds(options.ResendIntervalSeconds), PhoneNumbers.Mask(challenge.Phone)))
            : Outcome<ChallengeCreated>.Fail(IdentityErrors.SendFailed);
    }

    public async Task<Outcome<ChallengeResent>> ResendAsync(Guid challengeId, string locale, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var code = SecretHasher.NewOtpCode();
        ResendableChallenge challenge;
        await using (var connection = await database.OpenAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            var scope = new DbScope(connection, transaction);
            var found = await FindForResendAsync(scope, challengeId, ct);
            if (found is null) return Outcome<ChallengeResent>.Fail(IdentityErrors.ChallengeNotFound);
            challenge = found;
            var refusal = await ResendRefusalAsync(scope, challenge, now, ct);
            if (refusal is not null) return refusal;
            await ReplaceCodeAsync(scope, challenge.Id, code, now, ct);
            await transaction.CommitAsync(ct);
        }

        var isSent = await dispatch.SendAsync(
            new OtpMessage(challenge.Id, challenge.Phone, code, locale, challenge.Channel), ct);
        return isSent
            ? Outcome<ChallengeResent>.Ok(new ChallengeResent(now.AddSeconds(options.ResendIntervalSeconds)))
            : Outcome<ChallengeResent>.Fail(IdentityErrors.SendFailed);
    }

    /// <summary>null when this challenge may be resent now; otherwise why not.</summary>
    private async Task<Outcome<ChallengeResent>?> ResendRefusalAsync(DbScope scope, ResendableChallenge challenge,
        DateTimeOffset now, CancellationToken ct)
    {
        // 01 §1.2: PENDING, or SEND_FAILED (retry by resend). Anything else is finished.
        var isResendable = challenge.Status is OtpStatus.Pending or OtpStatus.SendFailed && challenge.ExpiresAt > now;
        if (!isResendable) return Outcome<ChallengeResent>.Fail(IdentityErrors.ChallengeNotPending);
        if (challenge.ResendCount >= options.MaxResends)
            return Outcome<ChallengeResent>.RateLimited(SecondsUntil(challenge.ExpiresAt, now));
        var nextSendAt = challenge.LastSentAt.AddSeconds(options.ResendIntervalSeconds);
        if (nextSendAt > now) return Outcome<ChallengeResent>.RateLimited(SecondsUntil(nextSendAt, now));

        var subjects = new LimitSubjects(challenge.Phone, challenge.IpHash, challenge.DeviceId);
        await OtpLimits.LockAsync(scope, subjects, ct);
        var retryAfterSeconds = await limits.SecondsUntilAllowedAsync(scope, subjects, ct);
        return retryAfterSeconds > 0 ? Outcome<ChallengeResent>.RateLimited(retryAfterSeconds) : null;
    }

    private static Outcome<ValidChallengeRequest> Validate(ChallengeRequest request)
    {
        var phone = request.Phone;
        if (!PhoneNumbers.IsIndianMobile(phone))
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation(
                "phone must be an Indian mobile number in E.164 form, e.g. +919876543210."));
        // V1 signs in with LOGIN only. TODO(R0, ST-012): STEP_UP challenges for signed-in users (API-10.6).
        if (request.Purpose != OtpPurpose.Login)
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation("purpose must be LOGIN."));
        var channel = request.Channel ?? OtpChannels.Sms;
        if (!OtpChannels.All.Contains(channel))
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation("channel must be SMS or WHATSAPP."));
        return Outcome<ValidChallengeRequest>.Ok(new ValidChallengeRequest(phone, channel,
            request.Locale is "kn" ? "kn" : "en"));
    }

    private static Task<ResendableChallenge?> FindForResendAsync(DbScope scope, Guid challengeId,
        CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<ResendableChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, channel, status, resend_count AS resendCount, ip_hash AS ipHash,
                   device_id AS deviceId, expires_at AS expiresAtUtc, last_sent_at AS lastSentAtUtc
            FROM identity.otp_challenges WHERE id = @challengeId FOR UPDATE
            """, new { challengeId }, scope.Transaction, cancellationToken: ct));

    /// <summary>A resend issues a new code with a fresh TTL; the old code stops working. Attempts carry over.</summary>
    private Task ReplaceCodeAsync(DbScope scope, Guid challengeId, string code, DateTimeOffset now,
        CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET code_hash = @codeHash, resend_count = resend_count + 1, last_sent_at = @now, expires_at = @expiresAt
            WHERE id = @challengeId
            """, new
        {
            challengeId,
            codeHash = hasher.HashOtpCode(challengeId, code),
            now,
            expiresAt = now.AddSeconds(options.CodeTtlSeconds)
        }, scope.Transaction, cancellationToken: ct));

    private Task InsertAsync(DbScope scope, NewChallenge challenge, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.otp_challenges
              (id, phone_e164, purpose, code_hash, channel, max_attempts, expires_at, ip_hash, device_id,
               created_at, last_sent_at)
            VALUES (@challengeId, @phone, @purpose, @codeHash, @channel, @maxAttempts, @expiresAt, @ipHash,
                    @deviceId, @now, @now)
            """, new
        {
            challengeId = challenge.Id,
            phone = challenge.Phone,
            purpose = OtpPurpose.Login,
            codeHash = hasher.HashOtpCode(challenge.Id, challenge.Code),
            channel = challenge.Channel,
            maxAttempts = (short)options.MaxVerifyAttempts,
            expiresAt = challenge.ExpiresAt,
            ipHash = challenge.IpHash,
            deviceId = challenge.DeviceId,
            now = challenge.CreatedAt
        }, scope.Transaction, cancellationToken: ct));

    private static int SecondsUntil(DateTimeOffset moment, DateTimeOffset now) =>
        (int)Math.Ceiling((moment - now).TotalSeconds);

    private sealed record ValidChallengeRequest(string Phone, string Channel, string Locale);

    private sealed record NewChallenge(Guid Id, string Phone, string Code, string Channel, byte[]? IpHash,
        string? DeviceId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record ResendableChallenge(Guid Id, string Phone, string Channel, string Status, short ResendCount,
        byte[]? IpHash, string? DeviceId, DateTime ExpiresAtUtc, DateTime LastSentAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
        public DateTimeOffset LastSentAt => new(LastSentAtUtc, TimeSpan.Zero);
    }
}
