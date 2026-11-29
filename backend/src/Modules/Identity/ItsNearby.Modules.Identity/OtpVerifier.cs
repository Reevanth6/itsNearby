using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.3: checks the code and signs the user in (ID-02, 01 §1.2, DB-01.1). The challenge row is locked, the
/// attempt counted, and the status flips PENDING → VERIFIED in one transaction, so a code works once (no
/// replay). After max attempts the challenge locks (brute force). Every failure says the same thing (no
/// enumeration). Verify requests are also limited per IP (03 §4.3, the "otp-verify" rate-limit policy).
/// </summary>
public sealed partial class OtpVerifier(IDbConnectionFactory database, IClock clock, SecretHasher hasher,
    UserAccounts users, SessionService sessions)
{
    public const int MaxDeviceIdLength = 128;

    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex SixDigits();

    public async Task<Outcome<SignedIn>> VerifyAsync(VerifyRequest request, RequestOrigin origin, CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<SignedIn>();
        var valid = validation.Value;

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var challenge = await connection.QuerySingleOrDefaultAsync<PendingChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, purpose, code_hash AS codeHash, status, attempts,
                   max_attempts AS maxAttempts, expires_at AS expiresAtUtc
            FROM identity.otp_challenges WHERE id = @challengeId FOR UPDATE
            """, new { challengeId = valid.ChallengeId }, transaction, cancellationToken: ct));
        var verifiedPhone = await CheckCodeAsync(scope, challenge, valid.Code, ct);
        if (!verifiedPhone.IsSuccess)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            return verifiedPhone.As<SignedIn>();
        }

        var (user, isNewUser) = await users.SignInAsync(scope, verifiedPhone.Value, origin.CorrelationId, ct);
        if (user.Status != UserStatus.Active)
        {
            await transaction.RollbackAsync(ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.AccountUnavailable);
        }

        var client = new SessionClient(valid.ClientType, valid.DeviceId ?? origin.DeviceId,
            origin.IpAddress is null ? null : hasher.HashIp(origin.IpAddress), origin.UserAgent);
        var signedIn = await sessions.StartAsync(scope, user, client, isNewUser, ct);
        await transaction.CommitAsync(ct);
        return Outcome<SignedIn>.Ok(signedIn);
    }

    /// <summary>The challenge's phone when the code is right (it is then VERIFIED); otherwise the failure.</summary>
    private async Task<Outcome<string>> CheckCodeAsync(DbScope scope, PendingChallenge? challenge, string code,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
        if (challenge is null || challenge.Purpose != OtpPurpose.Login)
            return Outcome<string>.Fail(IdentityErrors.InvalidOtp);
        switch (challenge.Status)
        {
            case OtpStatus.Verified: return Outcome<string>.Fail(IdentityErrors.UsedOtp);
            case OtpStatus.Expired: return Outcome<string>.Fail(IdentityErrors.ExpiredOtp);
            case OtpStatus.Locked: return Outcome<string>.RateLimited(SecondsUntil(challenge.ExpiresAt, now));
            case not OtpStatus.Pending: return Outcome<string>.Fail(IdentityErrors.InvalidOtp);
        }
        if (challenge.ExpiresAt <= now)
        {
            var expired = new ChallengeUpdate(challenge.Id, OtpStatus.Expired, challenge.Attempts, now);
            await SetStatusAsync(scope, expired, ct);
            return Outcome<string>.Fail(IdentityErrors.ExpiredOtp);
        }

        var attempts = (short)(challenge.Attempts + 1);
        if (hasher.OtpCodeMatches(challenge.CodeHash, challenge.Id, code))
        {
            await SetStatusAsync(scope, new ChallengeUpdate(challenge.Id, OtpStatus.Verified, attempts, now), ct);
            return Outcome<string>.Ok(challenge.Phone);
        }
        var status = attempts >= challenge.MaxAttempts ? OtpStatus.Locked : OtpStatus.Pending;
        await SetStatusAsync(scope, new ChallengeUpdate(challenge.Id, status, attempts, now), ct);
        return Outcome<string>.Fail(IdentityErrors.InvalidOtp);
    }

    private static Task SetStatusAsync(DbScope scope, ChallengeUpdate update, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET status = @status, attempts = @attempts,
                verified_at = CASE WHEN @status = @verified THEN @now ELSE verified_at END,
                locked_at = CASE WHEN @status = @locked THEN @now ELSE locked_at END
            WHERE id = @challengeId
            """, new
        {
            challengeId = update.ChallengeId,
            update.Status,
            update.Attempts,
            update.Now,
            verified = OtpStatus.Verified,
            locked = OtpStatus.Locked
        },
            scope.Transaction, cancellationToken: ct));

    private static int SecondsUntil(DateTimeOffset moment, DateTimeOffset now) =>
        (int)Math.Ceiling((moment - now).TotalSeconds);

    private static Outcome<ValidVerifyRequest> Validate(VerifyRequest request)
    {
        if (request.ChallengeId is not { } challengeId)
            return Outcome<ValidVerifyRequest>.Fail(IdentityErrors.Validation("challengeId is required."));
        if (request.Code is not { } code || !SixDigits().IsMatch(code))
            return Outcome<ValidVerifyRequest>.Fail(IdentityErrors.Validation("code must be 6 digits."));
        if (request.ClientType is not { } clientType || !ClientTypes.All.Contains(clientType))
            return Outcome<ValidVerifyRequest>.Fail(
                IdentityErrors.Validation("clientType must be WEB, ANDROID or IOS."));
        if (request.DeviceId is { Length: > MaxDeviceIdLength })
            return Outcome<ValidVerifyRequest>.Fail(
                IdentityErrors.Validation($"deviceId must be at most {MaxDeviceIdLength} characters."));
        return Outcome<ValidVerifyRequest>.Ok(new ValidVerifyRequest(challengeId, code, clientType, request.DeviceId));
    }

    private sealed record ValidVerifyRequest(Guid ChallengeId, string Code, string ClientType, string? DeviceId);

    private sealed record ChallengeUpdate(Guid ChallengeId, string Status, short Attempts, DateTimeOffset Now);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record PendingChallenge(Guid Id, string Phone, string Purpose, byte[] CodeHash, string Status,
        short Attempts, short MaxAttempts, DateTime ExpiresAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
    }
}
