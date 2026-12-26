using System.Data.Common;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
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
/// STEP_UP challenge sent to their own number for this very purpose (ST-115, S-7), inside a session that is still
/// live. The result is an opaque, single-use token (X-Step-Up-Token) bound to that session and one purpose, stored
/// only as its SHA-256.
/// </summary>
public sealed class StepUpService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    OtpCodeChecker codes, StepUpOptions options, IAuditLog audit, IAuditActors actors) : IStepUpGrants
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
        var session = await UserAccounts.LiveSessionAsync(scope, caller, ct);
        if (session is null) return Outcome<StepUpGranted>.Fail(IdentityErrors.SessionInvalid);

        var checkedCode = await codes.CheckAsync(scope,
            new CodeCheck(valid.ChallengeId, valid.Code, OtpPurpose.StepUp, session.Phone, valid.Purpose), ct);
        if (!checkedCode.Outcome.IsSuccess)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            codes.RecordCommitted(checkedCode);
            return checkedCode.Outcome.As<StepUpGranted>();
        }

        var granted = await IssueAsync(scope, caller.SessionId, valid.Purpose, valid.ChallengeId, ct);
        // ARC-05.1, DEC-038: a step-up is a security event, audited in its own transaction.
        await audit.WriteAsync(connection, transaction, new AuditEntry(AuditActions.AuthStepUp,
            AuditCategories.Security, AuditTargets.Session, caller.SessionId, actors.CurrentUser(caller.UserId),
            actors.CurrentCorrelationId())
        { Diff = new { kind = valid.Purpose } }, ct);
        await transaction.CommitAsync(ct);
        codes.RecordCommitted(checkedCode);
        return Outcome<StepUpGranted>.Ok(granted);
    }

    /// <summary>
    /// A new grant in the caller's transaction, once it has checked the code: one sent to the phone
    /// (<paramref name="challengeId"/>), or the authenticator app's (null). The caller audits it.
    /// </summary>
    internal async Task<StepUpGranted> IssueAsync(DbScope scope, Guid sessionId, string purpose, Guid? challengeId,
        CancellationToken ct)
    {
        var token = SecretHasher.NewOpaqueToken();
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(options.GrantMinutes);
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.step_up_grants
              (id, session_id, purpose, otp_challenge_id, expires_at, created_at, token_hash)
            VALUES (@id, @sessionId, @purpose, @challengeId, @expiresAt, @now, @tokenHash)
            """, new
        {
            id = ids.NewId(), sessionId, purpose, challengeId, expiresAt, now,
            tokenHash = SecretHasher.HashToken(token)
        }, scope.Transaction, cancellationToken: ct));
        return new StepUpGranted(token, expiresAt);
    }

    /// <summary>
    /// IStepUpGrants: uses up a grant inside the caller's transaction. Expired, used, other-session, other-purpose
    /// and logged-out tokens fail, as do tokens whose user is no longer active (the endpoint then answers
    /// 403 step_up_required).
    /// </summary>
    public async Task<bool> TryConsumeAsync(Guid sessionId, string purpose, string? stepUpToken,
        DbTransaction transaction, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(stepUpToken)) return false;
        var connection = transaction.Connection
            ?? throw new InvalidOperationException("Step-up grants must be spent inside an open transaction.");
        // The session must still be live and its user active: the JWT outlives logout by up to 15 min, and a
        // locked or deleted user must not finish a sensitive action (01 §1.3, T-02).
        var consumedId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            UPDATE identity.step_up_grants g SET used_at = @now
            FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE g.token_hash = @tokenHash AND g.session_id = @sessionId AND g.purpose = @purpose
              AND g.used_at IS NULL AND g.expires_at > @now
              AND s.id = g.session_id AND s.revoked_at IS NULL AND u.status = @active
            RETURNING g.id
            """, new
        {
            now = clock.UtcNow,
            tokenHash = SecretHasher.HashToken(stepUpToken),
            sessionId,
            purpose,
            active = UserStatus.Active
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
