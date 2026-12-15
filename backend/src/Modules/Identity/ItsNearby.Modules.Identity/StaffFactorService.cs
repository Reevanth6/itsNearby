using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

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
public sealed class StaffFactorService(IDbConnectionFactory database, IStepUpGrants stepUps,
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
        CheckCodeAsync(caller, request.Code, StaffFactorStatuses.Pending, ct);

    /// <summary>API-90.24: a code verifies this session for staff endpoints.</summary>
    public Task<Outcome<bool>> VerifyAsync(SignedInSession caller, StaffFactorCodeRequest request,
        CancellationToken ct) =>
        CheckCodeAsync(caller, request.Code, StaffFactorStatuses.Active, ct);

    private async Task<Outcome<bool>> CheckCodeAsync(SignedInSession caller, string? code, string expectedStatus,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var factor = await LockLiveFactorAsync(scope, caller.UserId, ct);
        var now = dependencies.Clock.UtcNow;
        if (factor is null || !CanTakeCode(factor, expectedStatus, now))
            return Outcome<bool>.Fail(expectedStatus == StaffFactorStatuses.Pending
                ? IdentityErrors.StaffFactorNotPending
                : IdentityErrors.StaffFactorNotEnrolled);
        if (audit.IsLocked(factor, now)) return Outcome<bool>.Fail(IdentityErrors.TotpLocked);

        var secret = dependencies.Secrets.Decrypt(factor.Id, factor.SecretCiphertext, factor.KeyVersion);
        if (Totp.MatchingStep(secret, code?.Trim() ?? "", now, factor.LastUsedStep) is not { } step)
        {
            var isLocked = await audit.RecordFailureAsync(scope, caller, factor, ct);
            await transaction.CommitAsync(ct);
            return Outcome<bool>.Fail(isLocked ? IdentityErrors.TotpLocked : IdentityErrors.TotpInvalid);
        }
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.staff_factors
            SET status = @active, confirmed_at = coalesce(confirmed_at, @now), last_used_step = @step,
                failed_attempts = 0
            WHERE id = @Id;
            UPDATE identity.sessions SET staff_verified_at = @now, staff_seen_at = @now WHERE id = @SessionId;
            """, new { active = StaffFactorStatuses.Active, now, step, factor.Id, caller.SessionId }, transaction,
            cancellationToken: ct));
        await audit.SignedInAsync(scope, caller, factor, isEnrolment: expectedStatus == StaffFactorStatuses.Pending,
            ct);
        await transaction.CommitAsync(ct);
        return Outcome<bool>.Ok(true);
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
            """, new { hash = dependencies.Secrets.HashEnrolmentCode(normalised), userId,
                now = dependencies.Clock.UtcNow }, scope.Transaction, cancellationToken: ct));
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
