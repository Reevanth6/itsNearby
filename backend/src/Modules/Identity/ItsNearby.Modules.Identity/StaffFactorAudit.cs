using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// The staff factor's locks and audit rows (design ST-091 §4 and §6, security review S-2, DEC-038). Every write is
/// in the caller's transaction, on the factor row it already holds locked.
/// </summary>
public sealed class StaffFactorAudit(IAuditLog audit, IAuditActors actors, StaffFactorOptions options, IClock clock,
    ILogger<StaffFactorAudit> logger)
{
    /// <summary>Locked for now, or until a reset after <see cref="StaffFactorOptions.LocksBeforeReset"/>.</summary>
    public bool IsLocked(LiveFactor factor, DateTimeOffset now) =>
        factor.LockCount >= options.LocksBeforeReset || factor.LockedUntil > now.UtcDateTime;

    /// <summary>
    /// Counts a wrong code and writes STAFF_FACTOR_CODE_REFUSED; the last allowed one locks the factor and writes
    /// STAFF_FACTOR_LOCKED instead. True when this
    /// attempt locked it. Locks are counted again from 1 once the window has passed.
    /// </summary>
    public async Task<bool> RecordFailureAsync(DbScope scope, SignedInSession caller, LiveFactor factor,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
        var failures = factor.FailedAttempts + 1;
        if (failures < options.MaxFailedAttempts)
        {
            await scope.Connection.ExecuteAsync(new CommandDefinition(
                "UPDATE identity.staff_factors SET failed_attempts = @failures WHERE id = @Id",
                new { failures, factor.Id }, scope.Transaction, cancellationToken: ct));
            // A right code sets the count back to 0, so without this row up to four guesses after each of the
            // owner's sign-ins would leave nothing behind (security scan 2026-12-26). The session it came from is
            // the row's actor session.
            await WriteAsync(scope, new AuditEntry(AuditActions.StaffFactorCodeRefused, AuditCategories.Security,
                AuditTargets.StaffFactor, factor.Id, actors.CurrentUser(caller.UserId),
                actors.CurrentCorrelationId())
            {
                Diff = new { count = failures }
            }, ct);
            return false;
        }
        var isInWindow = factor.LocksCountedFrom > now.UtcDateTime.AddHours(-options.LockWindowHours);
        var lockCount = isInWindow ? factor.LockCount + 1 : 1;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.staff_factors
            SET failed_attempts = 0, lock_count = @lockCount, locks_counted_from = @countedFrom,
                locked_until = @lockedUntil
            WHERE id = @Id
            """, new
        {
            lockCount, countedFrom = isInWindow ? factor.LocksCountedFrom : now.UtcDateTime,
            lockedUntil = now.AddMinutes(options.LockMinutes), factor.Id
        }, scope.Transaction, cancellationToken: ct));
        await WriteAsync(scope, new AuditEntry(AuditActions.StaffFactorLocked, AuditCategories.Security,
            AuditTargets.StaffFactor, factor.Id, actors.CurrentUser(caller.UserId), actors.CurrentCorrelationId())
        {
            Diff = new { count = lockCount }
        }, ct);
        // S-2: the lock that holds until a reset is an alert (an Error log event until ST-082 wires alerts).
        if (lockCount >= options.LocksBeforeReset)
            logger.LogError("Staff factor {FactorId} is locked until an admin resets it, after {LockCount} locks",
                factor.Id, lockCount);
        return true;
    }

    /// <summary>A staff sign-in (AUTH_LOGIN on the session), after the enrolment's row on a first code.</summary>
    public async Task SignedInAsync(DbScope scope, SignedInSession caller, LiveFactor factor, bool isEnrolment,
        CancellationToken ct)
    {
        var actor = actors.CurrentUser(caller.UserId);
        var correlationId = actors.CurrentCorrelationId();
        if (isEnrolment)
            await WriteAsync(scope, new AuditEntry(AuditActions.StaffFactorEnrolled,
                AuditCategories.Security, AuditTargets.StaffFactor, factor.Id, actor, correlationId)
            {
                Diff = new { kind = TotpKind }
            }, ct);
        await WriteAsync(scope, new AuditEntry(AuditActions.AuthLogin, AuditCategories.Security,
            AuditTargets.Session, caller.SessionId, actor, correlationId)
        { Diff = new { kind = TotpKind } }, ct);
    }

    /// <summary>A code typed again for one sensitive action (AUTH_STEPUP on the session, ST-081 design §2).</summary>
    public Task SteppedUpAsync(DbScope scope, SignedInSession caller, CancellationToken ct) =>
        WriteAsync(scope, new AuditEntry(AuditActions.AuthStepUp, AuditCategories.Security, AuditTargets.Session,
            caller.SessionId, actors.CurrentUser(caller.UserId), actors.CurrentCorrelationId())
        {
            // The message step-up's kind is its purpose; this one's says the code came from the app (DEC-076). The
            // app confirms one purpose alone, STAFF_ENFORCEMENT, which the reason code names.
            ReasonCode = StepUpPurposes.StaffEnforcement, Diff = new { kind = TotpKind }
        }, ct);

    /// <summary>A set-up still waiting, ended by its owner starting another.</summary>
    public Task ReplacedAsync(DbScope scope, SignedInSession caller, Guid factorId, CancellationToken ct) =>
        WriteAsync(scope, new AuditEntry(AuditActions.StaffFactorRevoked, AuditCategories.Security,
            AuditTargets.StaffFactor, factorId, actors.CurrentUser(caller.UserId), actors.CurrentCorrelationId())
        {
            ReasonCode = ReplacedReason, Diff = new { kind = TotpKind }
        }, ct);

    private Task WriteAsync(DbScope scope, AuditEntry entry, CancellationToken ct) =>
        audit.WriteAsync(scope.Connection, scope.Transaction, entry, ct);

    internal const string TotpKind = "TOTP";

    /// <summary>A set-up ended because its owner started another (ARC-05: every factor's end is recorded).</summary>
    public const string ReplacedReason = "REPLACED_BY_NEW_ENROLMENT";
}
