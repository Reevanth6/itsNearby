using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

public sealed record VerifyRequest(Guid? ChallengeId, string? Code, string? DeviceId, string? ClientType);

/// <summary>
/// API-10.3: checks the code and signs the user in (ID-02, DB-01.1). The challenge row is locked, the attempt
/// counted, and the status flips PENDING → VERIFIED in one transaction, so a code works once (no replay).
/// After max attempts the challenge locks (brute force). Every failure says the same thing (no enumeration).
/// </summary>
public sealed partial class OtpVerifier(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    SecretHasher hasher, SessionService sessions)
{
    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex SixDigits();

    public async Task<Outcome<SignedIn>> VerifyAsync(VerifyRequest request, RequestOrigin origin, CancellationToken ct)
    {
        var validationError = Validate(request);
        if (validationError is not null) return Outcome<SignedIn>.Fail(validationError);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var challenge = await connection.QuerySingleOrDefaultAsync<PendingChallenge>(new CommandDefinition("""
            SELECT id, phone_e164 AS phone, purpose, code_hash AS codeHash, status, attempts,
                   max_attempts AS maxAttempts, expires_at AS expiresAtUtc
            FROM identity.otp_challenges WHERE id = @challengeId FOR UPDATE
            """, new { challengeId = request.ChallengeId }, transaction, cancellationToken: ct));
        var now = clock.UtcNow;
        var checkedCode = await CheckCodeAsync(transaction, challenge, request.Code!, now, ct);
        if (checkedCode is not null)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            return checkedCode;
        }

        var (user, isNewUser) = await FindOrCreateUserAsync(transaction, challenge!.Phone, now, ct);
        if (user.Status != "ACTIVE")
        {
            await transaction.RollbackAsync(ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.AccountUnavailable);
        }

        var client = new SessionClient(request.ClientType!, request.DeviceId ?? origin.DeviceId,
            origin.IpAddress is null ? null : hasher.HashIp(origin.IpAddress), origin.UserAgent);
        var signedIn = await sessions.StartAsync(transaction, user, client, isNewUser, ct);
        await transaction.CommitAsync(ct);
        return Outcome<SignedIn>.Ok(signedIn);
    }

    /// <summary>null when the code is right (the challenge is then VERIFIED); otherwise the failure.</summary>
    private async Task<Outcome<SignedIn>?> CheckCodeAsync(NpgsqlTransaction transaction, PendingChallenge? challenge,
        string code, DateTimeOffset now, CancellationToken ct)
    {
        if (challenge is null || challenge.Purpose != "LOGIN") return Outcome<SignedIn>.Fail(IdentityErrors.InvalidOtp);
        switch (challenge.Status)
        {
            case "VERIFIED": return Outcome<SignedIn>.Fail(IdentityErrors.UsedOtp);
            case "EXPIRED": return Outcome<SignedIn>.Fail(IdentityErrors.ExpiredOtp);
            case "LOCKED": return Outcome<SignedIn>.RateLimited(SecondsUntil(challenge.ExpiresAt, now));
            case not "PENDING": return Outcome<SignedIn>.Fail(IdentityErrors.InvalidOtp);
        }
        if (challenge.ExpiresAt <= now)
        {
            await SetStatusAsync(transaction, challenge.Id, "EXPIRED", attempts: challenge.Attempts, now, ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.ExpiredOtp);
        }

        var attempts = (short)(challenge.Attempts + 1);
        if (hasher.OtpCodeMatches(challenge.CodeHash, challenge.Id, code))
        {
            await SetStatusAsync(transaction, challenge.Id, "VERIFIED", attempts, now, ct);
            return null;
        }
        var isLastAttempt = attempts >= challenge.MaxAttempts;
        await SetStatusAsync(transaction, challenge.Id, isLastAttempt ? "LOCKED" : "PENDING", attempts, now, ct);
        return Outcome<SignedIn>.Fail(IdentityErrors.InvalidOtp);
    }

    private static int SecondsUntil(DateTimeOffset moment, DateTimeOffset now) =>
        (int)Math.Ceiling((moment - now).TotalSeconds);

    private static Task SetStatusAsync(NpgsqlTransaction transaction, Guid challengeId, string status, short attempts,
        DateTimeOffset now, CancellationToken ct) =>
        transaction.Connection!.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.otp_challenges
            SET status = @status, attempts = @attempts,
                verified_at = CASE WHEN @status = 'VERIFIED' THEN @now ELSE verified_at END
            WHERE id = @challengeId
            """, new { challengeId, status, attempts, now }, transaction, cancellationToken: ct));

    private async Task<(UserRow User, bool IsNewUser)> FindOrCreateUserAsync(NpgsqlTransaction transaction,
        string phone, DateTimeOffset now, CancellationToken ct)
    {
        var connection = transaction.Connection!;
        // The unique index allows one live user per phone (ux_users_phone_active); ON CONFLICT covers a race.
        var createdId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            INSERT INTO identity.users (id, phone_e164, phone_verified_at, last_login_at)
            VALUES (@id, @phone, @now, @now)
            ON CONFLICT (phone_e164) WHERE status <> 'ANONYMISED' DO NOTHING
            RETURNING id
            """, new { id = ids.NewId(), phone, now }, transaction, cancellationToken: ct));
        var user = await connection.QuerySingleAsync<UserRow>(new CommandDefinition("""
            UPDATE identity.users SET last_login_at = @now, phone_verified_at = coalesce(phone_verified_at, @now)
            WHERE phone_e164 = @phone AND status <> 'ANONYMISED'
            RETURNING id, phone_e164 AS phone, display_name AS displayName, preferred_locale AS preferredLocale, status
            """, new { phone, now }, transaction, cancellationToken: ct));
        return (user, createdId is not null);
    }

    private static Error? Validate(VerifyRequest request)
    {
        if (request.ChallengeId is null) return IdentityErrors.Validation("challengeId is required.");
        if (request.Code is null || !SixDigits().IsMatch(request.Code))
            return IdentityErrors.Validation("code must be 6 digits.");
        if (request.ClientType is null || !ClientTypes.All.Contains(request.ClientType))
            return IdentityErrors.Validation("clientType must be WEB, ANDROID or IOS.");
        return null;
    }

    private sealed record PendingChallenge(Guid Id, string Phone, string Purpose, byte[] CodeHash, string Status,
        short Attempts, short MaxAttempts, DateTime ExpiresAtUtc)
    {
        public DateTimeOffset ExpiresAt => new(ExpiresAtUtc, TimeSpan.Zero);
    }
}
