using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// What a step-up grant unlocks (01 §1.3, 03 API-10.10/90.14/90.15, V2-OWN-01.3). A grant works for one purpose
/// only. Provisional list; each consumer endpoint names its purpose.
/// </summary>
public static class StepUpPurposes
{
    public const string AccountDeletion = "ACCOUNT_DELETION";
    public const string AccountClosure = "ACCOUNT_CLOSURE";
    public const string OwnershipTransfer = "OWNERSHIP_TRANSFER";
    public const string OwnerRemoval = "OWNER_REMOVAL";
    public const string OwnerGrant = "OWNER_GRANT";
    public const string AdminAction = "ADMIN_ACTION";
    public const string BillingChange = "BILLING_CHANGE";

    public static readonly string[] All =
        [AccountDeletion, AccountClosure, OwnershipTransfer, OwnerRemoval, OwnerGrant, AdminAction, BillingChange];
}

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
    OtpCodeChecker codes, StepUpOptions options)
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
        var phone = await LiveSessionPhoneAsync(scope, caller, ct);
        if (phone is null) return Outcome<StepUpGranted>.Fail(IdentityErrors.SessionInvalid);

        var verified = await codes.CheckAsync(scope,
            new CodeCheck(valid.ChallengeId, valid.Code, OtpPurpose.StepUp, ExpectedPhone: phone), ct);
        if (!verified.IsSuccess)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            return verified.As<StepUpGranted>();
        }

        var token = SecretHasher.NewOpaqueToken();
        var expiresAt = clock.UtcNow.AddMinutes(options.GrantMinutes);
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
            now = clock.UtcNow,
            tokenHash = SecretHasher.HashToken(token)
        }, transaction, cancellationToken: ct));
        // TODO(R0, ST-082): write the AUTH_STEPUP audit event in this transaction once admin.audit_events exists.
        await transaction.CommitAsync(ct);
        return Outcome<StepUpGranted>.Ok(new StepUpGranted(token, expiresAt));
    }

    /// <summary>
    /// Uses up a grant for this session and purpose: true once, then false. Expired, used, other-session or
    /// other-purpose tokens all fail (the endpoint then answers 403 step_up_required).
    /// </summary>
    public async Task<bool> ConsumeAsync(SignedInSession caller, string purpose, string? token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token)) return false;
        await using var connection = await database.OpenAsync(ct);
        var consumedId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            UPDATE identity.step_up_grants SET used_at = @now
            WHERE token_hash = @tokenHash AND session_id = @sessionId AND purpose = @purpose
              AND used_at IS NULL AND expires_at > @now
            RETURNING id
            """, new
        {
            now = clock.UtcNow,
            tokenHash = SecretHasher.HashToken(token),
            sessionId = caller.SessionId,
            purpose
        }, cancellationToken: ct));
        return consumedId is not null;
    }

    /// <summary>The account phone, when the session is the user's, not revoked, and the user is active.</summary>
    public static Task<string?> LiveSessionPhoneAsync(DbScope scope, SignedInSession caller, CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition("""
            SELECT u.phone_e164 FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE s.id = @sessionId AND s.user_id = @userId AND s.revoked_at IS NULL AND u.status = @active
            """, new { sessionId = caller.SessionId, userId = caller.UserId, active = UserStatus.Active },
            scope.Transaction, cancellationToken: ct));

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
