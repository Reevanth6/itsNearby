using Dapper;
using System.Data.Common;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>Step-up rules (01 §1.3): a fresh OTP unlocks one sensitive action for 5 minutes (provisional).</summary>
public sealed class StepUpOptions
{
    public const string Section = "Identity:StepUp";

    public int GrantMinutes { get; set; } = 5;

    public void EnsureValid()
    {
        if (GrantMinutes <= 0)
            throw new InvalidOperationException($"{Section}:GrantMinutes must be greater than 0 (was {GrantMinutes}).");
    }
}

/// <summary>The signed-in caller: user and session from the access token.</summary>
public sealed record SignedInSession(Guid UserId, Guid SessionId);

/// <summary>
/// API-10.6 step-up (ID-X1, T-02 account takeover). The user proves they still hold the account's phone with a
/// STEP_UP challenge sent to their own number, inside a session that is still live. The result is an opaque,
/// single-use token (X-Step-Up-Token) bound to that session and one purpose, stored only as its SHA-256.
/// </summary>
public sealed class StepUpService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    OtpCodeChecker codes, StepUpOptions options) : IStepUpGrants
{
    public async Task<Outcome<StepUpGranted>> GrantAsync(SignedInSession caller, StepUpRequest request,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<StepUpGranted>();
        var valid = validation.Value;

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var phone = await UserAccounts.LiveSessionPhoneAsync(scope, caller, ct);
        if (phone is null) return Outcome<StepUpGranted>.Fail(IdentityErrors.SessionInvalid);

        var verified = await codes.CheckAsync(scope,
            new CodeCheck(valid.ChallengeId, valid.Code, OtpPurpose.StepUp, ExpectedPhone: phone), ct);
        if (!verified.IsSuccess)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            return verified.As<StepUpGranted>();
        }

        var token = SecretHasher.NewOpaqueToken();
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(options.GrantMinutes);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.step_up_grants
              (id, session_id, purpose, otp_challenge_id, expires_at, created_at, token_hash)
            VALUES (@id, @sessionId, @purpose, @challengeId, @expiresAt, @now, @tokenHash)
            """, new
        {
            id = ids.NewId(),
            sessionId = caller.SessionId,
            purpose = valid.Purpose,
            challengeId = valid.ChallengeId,
            expiresAt,
            now,
            tokenHash = SecretHasher.HashToken(token)
        }, transaction, cancellationToken: ct));
        // TODO(R0, ST-082): write the AUTH_STEPUP audit event in this transaction once admin.audit_events exists.
        await transaction.CommitAsync(ct);
        return Outcome<StepUpGranted>.Ok(new StepUpGranted(token, expiresAt));
    }

    /// <summary>
    /// IStepUpGrants: uses up a grant inside the caller's transaction. Expired, used, other-session, other-purpose
    /// and logged-out tokens all fail (the endpoint then answers 403 step_up_required).
    /// </summary>
    public async Task<bool> TryConsumeAsync(Guid sessionId, string purpose, string? stepUpToken,
        DbTransaction transaction, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(stepUpToken)) return false;
        // A live transaction always has its connection; a finished one makes Npgsql throw (a caller bug).
        var connection = transaction.Connection!;
        // The session must still be live: the JWT outlives logout by up to 15 min (01 §1.3).
        var consumedId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            UPDATE identity.step_up_grants g SET used_at = @now
            FROM identity.sessions s
            WHERE g.token_hash = @tokenHash AND g.session_id = @sessionId AND g.purpose = @purpose
              AND g.used_at IS NULL AND g.expires_at > @now
              AND s.id = g.session_id AND s.revoked_at IS NULL
            RETURNING g.id
            """, new
        {
            now = clock.UtcNow,
            tokenHash = SecretHasher.HashToken(stepUpToken),
            sessionId,
            purpose
        }, transaction, cancellationToken: ct));
        return consumedId is not null;
    }

    private static Outcome<ValidStepUpRequest> Validate(StepUpRequest request)
    {
        if (request.ChallengeId is not { } challengeId)
            return Outcome<ValidStepUpRequest>.Fail(IdentityErrors.Validation("challengeId is required."));
        if (request.Code is not { } code || !OtpCodeChecker.IsWellFormed(code))
            return Outcome<ValidStepUpRequest>.Fail(IdentityErrors.Validation("code must be 6 digits."));
        if (request.Purpose is not { } purpose || !StepUpPurposes.All.Contains(purpose))
            return Outcome<ValidStepUpRequest>.Fail(IdentityErrors.Validation(
                $"purpose must be one of {string.Join(", ", StepUpPurposes.All)}."));
        return Outcome<ValidStepUpRequest>.Ok(new ValidStepUpRequest(challengeId, code, purpose));
    }

    private sealed record ValidStepUpRequest(Guid ChallengeId, string Code, string Purpose);
}
