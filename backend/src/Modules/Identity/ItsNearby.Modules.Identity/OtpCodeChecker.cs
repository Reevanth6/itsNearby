using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// A code to check: the challenge, the code, the purpose it must have, and for step-up whose phone and which action it
/// was sent for (ST-115, S-7).
/// </summary>
public sealed record CodeCheck(Guid ChallengeId, string Code, string Purpose, string? ExpectedPhone = null,
    string? StepUpPurpose = null);

/// <summary>A check's outcome and the channel its challenge was sent on (null when there is no such challenge).</summary>
public sealed record CheckedCode(Outcome<string> Outcome, string? Channel);

/// <summary>
/// The one OTP code check used by sign-in (API-10.3) and step-up (API-10.6), 01 §1.2 / DB-01.1. The challenge
/// row is locked, the attempt counted, and the status flips PENDING → VERIFIED inside the caller's transaction,
/// so a code works once (no replay). After max attempts the challenge locks (brute force). A wrong purpose, another
/// action's code or someone else's challenge fails like a wrong code (no enumeration) and doesn't spend an attempt.
/// </summary>
public sealed partial class OtpCodeChecker(IClock clock, SecretHasher hasher, OtpMetrics metrics)
{
    // [0-9], not \d, which takes the digits of every script; \z, not $, as in PhoneNumbers.
    [GeneratedRegex(@"^[0-9]{6}\z")]
    private static partial Regex SixDigits();

    public static bool IsWellFormed(string code) => SixDigits().IsMatch(code);

    /// <summary>
    /// The challenge's phone when the code is right (it is then VERIFIED); otherwise the failure. Not counted here:
    /// the caller counts it with <see cref="RecordCommitted"/> once its transaction commits, so a check that is
    /// rolled back is never counted (CS-47).
    /// </summary>
    public async Task<CheckedCode> CheckAsync(DbScope scope, CodeCheck check, CancellationToken ct)
    {
        var challenge = await scope.Connection.QuerySingleOrDefaultAsync<PendingChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, purpose, step_up_purpose AS stepUpPurpose, channel,
                   code_hash AS codeHash, status, attempts, max_attempts AS maxAttempts, expires_at AS expiresAtUtc
            FROM identity.otp_challenges WHERE id = @challengeId FOR UPDATE
            """, new { challengeId = check.ChallengeId }, scope.Transaction, cancellationToken: ct));
        if (challenge is null || challenge.Purpose != check.Purpose || challenge.StepUpPurpose != check.StepUpPurpose
            || (check.ExpectedPhone is not null && challenge.Phone != check.ExpectedPhone))
            return new CheckedCode(Outcome<string>.Fail(IdentityErrors.InvalidOtp), challenge?.Channel);
        return new CheckedCode(await CheckPendingAsync(scope, challenge, check.Code, ct), challenge.Channel);
    }

    /// <summary>Counts a check whose transaction has committed in <c>otp_verifies_total</c>.</summary>
    public void RecordCommitted(CheckedCode checkedCode) =>
        metrics.RecordVerify(checkedCode.Outcome.IsSuccess ? OtpMetrics.Verified : checkedCode.Outcome.Error.Code,
            checkedCode.Channel);

    private async Task<Outcome<string>> CheckPendingAsync(DbScope scope, PendingChallenge challenge, string code,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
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
        }, scope.Transaction, cancellationToken: ct));

    private static int SecondsUntil(DateTimeOffset moment, DateTimeOffset now) =>
        (int)Math.Ceiling((moment - now).TotalSeconds);

    private sealed record ChallengeUpdate(Guid ChallengeId, string Status, short Attempts, DateTimeOffset Now);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record PendingChallenge(Guid Id, string Phone, string Purpose, string? StepUpPurpose,
        string Channel, byte[] CodeHash, string Status, short Attempts, short MaxAttempts, DateTime ExpiresAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
    }
}
