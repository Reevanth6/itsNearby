using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>API-90.22 response: shown once, never stored in clear or returned again (ST-091 S-3).</summary>
public sealed record StaffFactorEnrolmentDto(string Secret, string OtpauthUri);

public sealed record EnrolStaffFactorRequest(string? EnrolmentCode);

public sealed record StaffFactorCodeRequest(string? Code);

/// <summary>What the staff factor service needs besides the database (CS-13: at most 4 parameters).</summary>
public sealed record StaffFactorDependencies(IClock Clock, IIdGenerator Ids, StaffFactorOptions Options,
    StaffFactorSecrets Secrets);

/// <summary>
/// ST-091 (design §4, DEC-040): a staff member enrols a TOTP authenticator with a one-time enrolment code and a
/// step-up, confirms it with a first code, and verifies a code on each session. Each call locks the staff member's
/// factor row, so guesses from several sessions share one count (CS-46); a wrong code's count is committed before
/// the 401 (architect §9). A verified session, its audit rows and the used step commit together (CS-47).
/// </summary>
public sealed class StaffFactorService(IDbConnectionFactory database, StepUpService stepUps,
    StaffFactorAudit audit, StaffFactorDependencies dependencies)
{
    private readonly StaffFactorOptions options = dependencies.Options;

    /// <summary>API-90.22.</summary>
    public async Task<Outcome<StaffFactorEnrolmentDto>> EnrolAsync(SignedInSession caller,
        EnrolStaffFactorRequest request, string? stepUpToken, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (!await stepUps.TryConsumeAsync(caller.SessionId, StepUpPurposes.AdminAction, stepUpToken, transaction, ct))
            return Outcome<StaffFactorEnrolmentDto>.Fail(IdentityErrors.StepUpRequired);
        var scope = new DbScope(connection, transaction);
        var live = await LockLiveFactorAsync(scope, caller.UserId, ct);
        if (live?.Status == StaffFactorStatuses.Active)
            return Outcome<StaffFactorEnrolmentDto>.Fail(IdentityErrors.StaffFactorActive);
        // 128 random bits (S-1): guessing is not a threat, so a wrong code only refuses, with no count.
        if (!await UseEnrolmentCodeAsync(scope, caller.UserId, request.EnrolmentCode, ct))
            return Outcome<StaffFactorEnrolmentDto>.Fail(IdentityErrors.EnrolmentCodeInvalid);
        var now = dependencies.Clock.UtcNow;
        if (live is not null)
        {
            await RevokeAsync(scope, live.Id, now, ct);
            await audit.ReplacedAsync(scope, caller, live.Id, ct);
        }

        var factorId = dependencies.Ids.NewId();
        var secret = Totp.NewSecret();
        var encrypted = dependencies.Secrets.Encrypt(factorId, secret);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.staff_factors (id, user_id, kind, status, secret_ciphertext, key_version, created_at)
            VALUES (@factorId, @UserId, 'TOTP', @pending, @Ciphertext, @KeyVersion, @now)
            """, new
        {
            factorId, caller.UserId, pending = StaffFactorStatuses.Pending, encrypted.Ciphertext,
            encrypted.KeyVersion, now
        }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return Outcome<StaffFactorEnrolmentDto>.Ok(
            new StaffFactorEnrolmentDto(Totp.Base32(secret), Totp.KeyUri(secret, KeyLabel)));
    }

    /// <summary>API-90.23: the first code makes the factor ACTIVE and verifies this session.</summary>
    public Task<Outcome<bool>> ConfirmAsync(SignedInSession caller, StaffFactorCodeRequest request,
        CancellationToken ct) =>
        SignInAsync(caller, request.Code, StaffFactorStatuses.Pending, ct);

    /// <summary>API-90.24: a code verifies this session for staff endpoints.</summary>
    public Task<Outcome<bool>> VerifyAsync(SignedInSession caller, StaffFactorCodeRequest request,
        CancellationToken ct) =>
        SignInAsync(caller, request.Code, StaffFactorStatuses.Active, ct);

    /// <summary>
    /// API-90.25 (ST-081 design §2, DEC-076): a new code buys one grant for one suspension or lock. It shares the
    /// factor's lock and count of wrong codes, and leaves the session's 12-hour verification as it is (DEC-040).
    /// </summary>
    public async Task<Outcome<StepUpGranted>> StepUpAsync(SignedInSession caller, StaffFactorCodeRequest request,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var used = await UseCodeAsync(scope, caller, request.Code, StaffFactorStatuses.Active, ct);
        if (!used.IsSuccess) return used.As<StepUpGranted>();
        var granted = await stepUps.IssueAsync(scope, caller.SessionId, StepUpPurposes.StaffEnforcement, null, ct);
        await audit.SteppedUpAsync(scope, caller, ct);
        await transaction.CommitAsync(ct);
        return Outcome<StepUpGranted>.Ok(granted);
    }

    private async Task<Outcome<bool>> SignInAsync(SignedInSession caller, string? code, string expectedStatus,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var used = await UseCodeAsync(scope, caller, code, expectedStatus, ct);
        if (!used.IsSuccess) return used.As<bool>();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE identity.sessions SET staff_verified_at = @now, staff_seen_at = @now WHERE id = @SessionId",
            new { now = dependencies.Clock.UtcNow, caller.SessionId }, transaction, cancellationToken: ct));
        await audit.SignedInAsync(scope, caller, used.Value, isEnrolment: expectedStatus == StaffFactorStatuses.Pending,
            ct);
        await transaction.CommitAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    /// <summary>
    /// Checks a code on the locked factor and marks its step used, in the caller's transaction. A wrong code's count
    /// is committed here, so <b>a failed outcome leaves the transaction ended</b>: the caller writes nothing before
    /// this call and returns the failure at once. On success the caller commits.
    /// </summary>
    private async Task<Outcome<LiveFactor>> UseCodeAsync(DbScope scope, SignedInSession caller, string? code,
        string expectedStatus, CancellationToken ct)
    {
        var factor = await LockLiveFactorAsync(scope, caller.UserId, ct);
        var now = dependencies.Clock.UtcNow;
        if (factor is null || !CanTakeCode(factor, expectedStatus, now))
            return Outcome<LiveFactor>.Fail(expectedStatus == StaffFactorStatuses.Pending
                ? IdentityErrors.StaffFactorNotPending
                : IdentityErrors.StaffFactorNotEnrolled);
        if (audit.IsLocked(factor, now)) return Outcome<LiveFactor>.Fail(IdentityErrors.TotpLocked);

        var secret = dependencies.Secrets.Decrypt(factor.Id, factor.SecretCiphertext, factor.KeyVersion);
        if (Totp.MatchingStep(secret, code?.Trim() ?? "", now, factor.LastUsedStep) is not { } step)
        {
            var isLocked = await audit.RecordFailureAsync(scope, caller, factor, ct);
            await scope.Transaction.CommitAsync(ct);
            return Outcome<LiveFactor>.Fail(isLocked ? IdentityErrors.TotpLocked : IdentityErrors.TotpInvalid);
        }
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.staff_factors
            SET status = @active, confirmed_at = coalesce(confirmed_at, @now), last_used_step = @step,
                failed_attempts = 0
            WHERE id = @Id
            """, new { active = StaffFactorStatuses.Active, now, step, factor.Id }, scope.Transaction,
            cancellationToken: ct));
        return Outcome<LiveFactor>.Ok(factor);
    }

    /// <summary>The factor is in the expected state, and a set-up is still within its time (S-3).</summary>
    private bool CanTakeCode(LiveFactor factor, string expectedStatus, DateTimeOffset now)
    {
        if (factor.Status != expectedStatus) return false;
        // S-3: a set-up not confirmed in time is dead; enrolling again needs a new enrolment code.
        return expectedStatus != StaffFactorStatuses.Pending
               || factor.CreatedAt >= now.UtcDateTime.AddMinutes(-options.PendingMinutes);
    }

    private async Task<bool> UseEnrolmentCodeAsync(DbScope scope, Guid userId, string? code, CancellationToken ct)
    {
        if (StaffEnrolmentCodes.Normalise(code) is not { } normalised) return false;
        var usedId = await scope.Connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
            UPDATE identity.staff_enrolment_codes SET used_at = @now
            WHERE code_hash = @hash AND user_id = @userId AND used_at IS NULL AND expires_at > @now
            RETURNING id
            """, new
        {
            hash = dependencies.Secrets.HashEnrolmentCode(normalised), userId,
            now = dependencies.Clock.UtcNow
        }, scope.Transaction, cancellationToken: ct));
        return usedId is not null;
    }

    private static Task<LiveFactor?> LockLiveFactorAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<LiveFactor?>(new CommandDefinition("""
            SELECT id, status, secret_ciphertext AS secretCiphertext, key_version AS keyVersion,
                   last_used_step AS lastUsedStep, failed_attempts AS failedAttempts, lock_count AS lockCount,
                   locks_counted_from AS locksCountedFrom, locked_until AS lockedUntil, created_at AS createdAt
            FROM identity.staff_factors
            WHERE user_id = @userId AND status IN ('PENDING', 'ACTIVE')
            FOR UPDATE
            """, new { userId }, scope.Transaction, cancellationToken: ct));

    // The app clock, like the set-up's 15 minutes it is checked against (CS-47: one source of time per rule).
    private static Task RevokeAsync(DbScope scope, Guid factorId, DateTimeOffset now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.staff_factors SET status = @revoked, revoked_at = @now WHERE id = @factorId
            """, new { factorId, revoked = StaffFactorStatuses.Revoked, now }, scope.Transaction,
            cancellationToken: ct));

    // The phone number never goes into an authenticator app (05 §4 minimisation).
    private const string KeyLabel = "staff";
}

/// <summary>A staff member's PENDING or ACTIVE factor, locked for the call. Timestamps as Npgsql reads them.</summary>
public sealed record LiveFactor(Guid Id, string Status, byte[] SecretCiphertext, short KeyVersion, long? LastUsedStep,
    int FailedAttempts, int LockCount, DateTime? LocksCountedFrom, DateTime? LockedUntil, DateTime CreatedAt);
