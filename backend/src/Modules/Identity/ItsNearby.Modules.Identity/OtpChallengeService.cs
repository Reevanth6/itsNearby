using System.Net;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.1 create and API-10.2 resend an OTP challenge (ID-02, 01 §1.2, DB-01.1, T-01 SMS pumping).
/// Every send (a new challenge or a resend) is checked against the same limits under the same locks and counted in the
/// day's cap, then committed before the provider call, so a failed send still counts and no connection waits on the
/// provider. While the provider's circuit is open, nothing is read or written.
/// </summary>
public sealed class OtpChallengeService(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, OtpDispatch dispatch,
    OtpLimits limits, OtpDailyCap dailyCap, SecretHasher hasher, OtpOptions options)
{
    /// <summary>
    /// Once a send is counted and committed it runs to its own deadline, also when the caller hangs up: the provider
    /// may have the message and bill it, so its outcome is still recorded (security ST-094 S-4).
    /// </summary>
    private static readonly CancellationToken SendAnyway = CancellationToken.None;

    public async Task<Outcome<ChallengeCreated>> CreateAsync(ChallengeRequest request, RequestOrigin origin,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<ChallengeCreated>();
        var valid = validation.Value;
        if (dispatch.RefusesWhileProviderDown(valid.Channel))
            return Outcome<ChallengeCreated>.Fail(IdentityErrors.SendFailed);
        var now = clock.UtcNow;
        NewChallenge challenge;

        await using (var connection = await database.OpenAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            var scope = new DbScope(connection, transaction);
            var phone = await PhoneToSendToAsync(scope, valid, origin.SignedIn, ct);
            if (!phone.IsSuccess) return phone.As<ChallengeCreated>();
            challenge = new NewChallenge(ids.NewId(), phone.Value, valid.Purpose, valid.StepUpPurpose,
                SecretHasher.NewOtpCode(), valid.Channel, LimitedIpHashOf(origin), origin.DeviceId, now,
                now.AddSeconds(options.CodeTtlSeconds));
            var subjects = new LimitSubjects(challenge.Phone, challenge.IpHash, challenge.DeviceId,
                challenge.Purpose);
            await OtpLimits.LockAsync(scope, subjects, ct);
            var refusal = await limits.RefusalAsync<ChallengeCreated>(scope, subjects, ct);
            if (refusal is not null) return refusal;
            await InsertAsync(scope, challenge, ct);
            // Returning without the commit rolls back what was written above: no challenge is kept (CS-47).
            if (!await dailyCap.TryCountAsync(scope, challenge.Channel, ct))
                return Outcome<ChallengeCreated>.Unavailable(OtpDailyCap.RetryAfterSeconds);
            await transaction.CommitAsync(ct);
        }

        var isSent = await dispatch.SendAsync(new OtpMessage(challenge.Id, challenge.Phone, challenge.Code,
            valid.Locale, challenge.Channel), SendAnyway);
        return isSent
            ? Outcome<ChallengeCreated>.Ok(new ChallengeCreated(challenge.Id, challenge.ExpiresAt,
                now.AddSeconds(options.ResendIntervalSeconds), PhoneNumbers.Mask(challenge.Phone)))
            : Outcome<ChallengeCreated>.Fail(IdentityErrors.SendFailed);
    }

    public async Task<Outcome<ChallengeResent>> ResendAsync(Guid challengeId, string locale, CancellationToken ct)
    {
        if (dispatch.RefusesWhileProviderDown(options.Channel))
            return Outcome<ChallengeResent>.Fail(IdentityErrors.SendFailed);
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
            // Rolled back too, so the code already sent still works (CS-47).
            if (!await dailyCap.TryCountAsync(scope, challenge.Channel, ct))
                return Outcome<ChallengeResent>.Unavailable(OtpDailyCap.RetryAfterSeconds);
            await transaction.CommitAsync(ct);
        }

        var isSent = await dispatch.SendAsync(
            new OtpMessage(challenge.Id, challenge.Phone, code, locale, challenge.Channel), SendAnyway);
        return isSent
            ? Outcome<ChallengeResent>.Ok(new ChallengeResent(now.AddSeconds(options.ResendIntervalSeconds)))
            : Outcome<ChallengeResent>.Fail(IdentityErrors.SendFailed);
    }

    /// <summary>
    /// The phone given, for LOGIN. API-10.6: a STEP_UP code goes only to the signed-in user's own phone, in a live
    /// session. A page knows that phone masked only, so it may leave it out (ST-115); one it gives must be the
    /// account's.
    /// </summary>
    private static async Task<Outcome<string>> PhoneToSendToAsync(DbScope scope, ValidChallengeRequest valid,
        SignedInSession? caller, CancellationToken ct)
    {
        if (valid.Purpose != OtpPurpose.StepUp) return Outcome<string>.Ok(valid.Phone!);
        var session = caller is null ? null : await UserAccounts.LiveSessionAsync(scope, caller, ct);
        if (session is null) return Outcome<string>.Fail(IdentityErrors.SessionInvalid);
        return valid.Phone is null || valid.Phone == session.Phone
            ? Outcome<string>.Ok(session.Phone)
            : Outcome<string>.Fail(IdentityErrors.StepUpPhoneMismatch);
    }

    /// <summary>null when this challenge may be resent now; otherwise why not.</summary>
    private async Task<Outcome<ChallengeResent>?> ResendRefusalAsync(DbScope scope, ResendableChallenge challenge,
        DateTimeOffset now, CancellationToken ct)
    {
        // 01 §1.2: PENDING, or SEND_FAILED (retry by resend). Anything else is finished, and so is a challenge on a
        // channel no longer used.
        var isResendable = challenge.Status is OtpStatus.Pending or OtpStatus.SendFailed && challenge.ExpiresAt > now
            && challenge.Channel == options.Channel;
        if (!isResendable) return Outcome<ChallengeResent>.Fail(IdentityErrors.ChallengeNotPending);
        if (challenge.ResendCount >= options.MaxResends)
            return Outcome<ChallengeResent>.RateLimited(SecondsUntil(challenge.ExpiresAt, now));
        var nextSendAt = challenge.LastSentAt.AddSeconds(options.ResendIntervalSeconds);
        if (nextSendAt > now) return Outcome<ChallengeResent>.RateLimited(SecondsUntil(nextSendAt, now));

        var subjects = new LimitSubjects(challenge.Phone, challenge.IpHash, challenge.DeviceId, challenge.Purpose);
        await OtpLimits.LockAsync(scope, subjects, ct);
        return await limits.RefusalAsync<ChallengeResent>(scope, subjects, ct);
    }

    private Outcome<ValidChallengeRequest> Validate(ChallengeRequest request)
    {
        var phone = request.Phone;
        var isStepUp = request.Purpose == OtpPurpose.StepUp;
        if (!PhoneNumbers.IsIndianMobile(phone) && !(isStepUp && phone is null))
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation(
                "phone must be an Indian mobile number in E.164 form, e.g. +919876543210."));
        // BRANCH_PHONE_VERIFY arrives with provider onboarding (ST-051).
        if (request.Purpose is not { } purpose || purpose is not (OtpPurpose.Login or OtpPurpose.StepUp))
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation("purpose must be LOGIN or STEP_UP."));
        if (isStepUp && (request.StepUpPurpose is null || !StepUpPurposes.All.Contains(request.StepUpPurpose)))
            return Outcome<ValidChallengeRequest>.Fail(IdentityErrors.Validation(
                $"stepUpPurpose must be one of {string.Join(", ", StepUpPurposes.All)}."));
        var channel = request.Channel ?? options.Channel;
        if (channel != options.Channel)
            return Outcome<ValidChallengeRequest>.Fail(
                IdentityErrors.Validation($"channel must be {options.Channel}."));
        return Outcome<ValidChallengeRequest>.Ok(new ValidChallengeRequest(phone, purpose,
            isStepUp ? request.StepUpPurpose : null, channel, request.Locale is "kn" ? "kn" : "en"));
    }

    private static Task<ResendableChallenge?> FindForResendAsync(DbScope scope, Guid challengeId,
        CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<ResendableChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, purpose, channel, status, resend_count AS resendCount, ip_hash AS ipHash,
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
              (id, phone_e164, purpose, step_up_purpose, code_hash, channel, max_attempts, expires_at, ip_hash,
               device_id, created_at, last_sent_at)
            VALUES (@challengeId, @phone, @purpose, @stepUpPurpose, @codeHash, @channel, @maxAttempts, @expiresAt,
                    @ipHash, @deviceId, @now, @now)
            """, new
        {
            challengeId = challenge.Id,
            phone = challenge.Phone,
            purpose = challenge.Purpose,
            stepUpPurpose = challenge.StepUpPurpose,
            codeHash = hasher.HashOtpCode(challenge.Id, challenge.Code),
            channel = challenge.Channel,
            maxAttempts = (short)options.MaxVerifyAttempts,
            expiresAt = challenge.ExpiresAt,
            ipHash = challenge.IpHash,
            deviceId = challenge.DeviceId,
            now = challenge.CreatedAt
        }, scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// What the per-IP limit counts by: an IPv6 address by its /64, or one host could take a new address for every code
    /// (ST-094 D-1). Only for this limit: sessions and the audit log keep the whole address's hash.
    /// </summary>
    private byte[]? LimitedIpHashOf(RequestOrigin origin) =>
        IPAddress.TryParse(origin.IpAddress, out var address) ? hasher.HashIp(IpPrefixes.Of(address)) : null;

    private static int SecondsUntil(DateTimeOffset moment, DateTimeOffset now) =>
        (int)Math.Ceiling((moment - now).TotalSeconds);

    // No phone: a STEP_UP code, for the account's own.
    private sealed record ValidChallengeRequest(string? Phone, string Purpose, string? StepUpPurpose, string Channel,
        string Locale);

    private sealed record NewChallenge(Guid Id, string Phone, string Purpose, string? StepUpPurpose, string Code,
        string Channel, byte[]? IpHash, string? DeviceId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record ResendableChallenge(Guid Id, string Phone, string Purpose, string Channel, string Status,
        short ResendCount, byte[]? IpHash, string? DeviceId, DateTime ExpiresAtUtc, DateTime LastSentAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
        public DateTimeOffset LastSentAt => new(LastSentAtUtc, TimeSpan.Zero);
    }
}
