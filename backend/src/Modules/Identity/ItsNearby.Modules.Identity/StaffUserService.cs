using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-90.15 (ST-081 design §3, §5; DEC-076): a PLATFORM_ADMIN finds a person by phone, reads their page, and locks or
/// unlocks them. Nobody looks at themself, another PLATFORM_ADMIN, or anyone they share a business with.
/// </summary>
public sealed class StaffUserService(IDbConnectionFactory database, StaffUserReader reader,
    IStaffEnforcement enforcement, StaffUserWriter writer)
{
    /// <summary>
    /// One look-up: counted, audited and committed before the answer, also when nothing was found or the person may
    /// not be shown.
    /// </summary>
    public async Task<Outcome<FoundUserDto>> FindAsync(Guid caller, FindUserRequest request, CancellationToken ct)
    {
        var phone = IndianPhone.ToE164(request.Phone);
        if (!PhoneNumbers.IsIndianMobile(phone)) return Outcome<FoundUserDto>.Fail(IdentityErrors.InvalidLookupPhone);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        if (await writer.LookupWaitSecondsAsync(scope, caller, ct) is { } waitSeconds)
            return Outcome<FoundUserDto>.RateLimited(waitSeconds);
        var userId = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT id FROM identity.users WHERE phone_e164 = @phone AND status <> @anonymised",
            new { phone, anonymised = UserStatus.Anonymised }, transaction, cancellationToken: ct));
        await writer.RecordLookupAsync(scope, caller, userId, ct);
        var found = userId is { } id ? await reader.ReadAsync(scope, caller, id, ct) : null;
        await transaction.CommitAsync(ct);
        if (found is null) return Outcome<FoundUserDto>.Ok(new FoundUserDto(null));
        return found.IsSuccess
            ? Outcome<FoundUserDto>.Ok(new FoundUserDto(found.Value))
            : found.As<FoundUserDto>();
    }

    /// <summary>
    /// A person's page by id, for a link from a business. Audited like a look-up, and committed before the answer
    /// (security scan 2026-12-26): whose page an admin read leaves a trace whichever way they reached it. Not counted
    /// in the look-up limit, which is against trying phone numbers: an id comes from a business the admin already
    /// sees. Audited whatever the answer, as a look-up is (<see cref="FindAsync"/>): the row says the admin asked
    /// for this person's page, also when there is no such person or they may not be shown it.
    /// </summary>
    public async Task<Outcome<StaffUserDto>> GetAsync(Guid caller, Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var found = await reader.ReadAsync(scope, caller, userId, ct);
        await writer.RecordViewAsync(scope, caller, userId, ct);
        await transaction.CommitAsync(ct);
        return found;
    }

    /// <summary>ACTIVE → LOCKED: their sessions end, and signing in is refused.</summary>
    public Task<Outcome<UserStatusDto>> LockAsync(EnforcingAdmin admin, Guid userId, EnforcementRequest request,
        CancellationToken ct) => ChangeAsync(admin, new AccountChange(userId, AccountMove.Lock, request), ct);

    /// <summary>LOCKED → ACTIVE, with every session made meanwhile ended first (design §5, D-3).</summary>
    public Task<Outcome<UserStatusDto>> UnlockAsync(EnforcingAdmin admin, Guid userId, EnforcementRequest request,
        CancellationToken ct) => ChangeAsync(admin, new AccountChange(userId, AccountMove.Unlock, request), ct);

    /// <summary>
    /// The user row is held <c>FOR NO KEY UPDATE</c>, then the sessions, in the order a refresh takes them, so the
    /// two can't deadlock (CS-45) and a refresh that waited finds the account locked (BUG-080). The sessions are
    /// ended in a later statement than the lock, so a sign-in that came first is seen. No version is asked, on unlock
    /// too: signing in raises it even for a locked account, so the person could keep an admin at 412 (D-4).
    /// </summary>
    private async Task<Outcome<UserStatusDto>> ChangeAsync(EnforcingAdmin admin, AccountChange change,
        CancellationToken ct)
    {
        if (EnforcementRules.ProblemOf(change.Request, change.Move.Reasons) is { } invalid)
            return Outcome<UserStatusDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Spends the grant; every refusal after it returns without a commit, so the grant comes back.
        if (await enforcement.RefusalAsync(connection, transaction, admin, ct) is { } refusal)
            return Outcome<UserStatusDto>.Fail(refusal);
        var scope = new DbScope(connection, transaction);
        var status = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT status FROM identity.users WHERE id = @UserId FOR NO KEY UPDATE", new { change.UserId },
            transaction, cancellationToken: ct));
        if (status is null) return Outcome<UserStatusDto>.Fail(IdentityErrors.UserNotFound);
        if (await reader.IsTiedAsync(scope, admin.UserId, change.UserId, ct))
            return Outcome<UserStatusDto>.Fail(IdentityErrors.UserConflictOfInterest);
        if (status != change.Move.From) return Outcome<UserStatusDto>.Fail(change.Move.WrongState);
        // The user row is held, so the lock this reads is the one being opened.
        if (change.Move == AccountMove.Unlock && !EnforcementRules.Opens(
                await reader.LockReasonAsync(scope, change.UserId, ct), change.Request.ReasonCode))
            return Outcome<UserStatusDto>.Fail(IdentityErrors.OwnershipProofsRequired);
        await writer.MoveAsync(scope, admin.UserId, change, ct);
        // A claim approved just before the lock left the business with no owner (design §6): the unlock mends it. The
        // user row is held, so the grant's own consumer comes wholly before or after this.
        if (change.Move == AccountMove.Unlock)
            await writer.GrantOwnershipsAsync(scope, admin.UserId, change.UserId,
                await reader.MissingOwnershipsAsync(scope, change.UserId, ct), ct);
        await transaction.CommitAsync(ct);
        return Outcome<UserStatusDto>.Ok(new UserStatusDto(change.UserId, change.Move.To));
    }
}

/// <summary>Locking and unlocking: from which status to which, why, and what is recorded.</summary>
public sealed record AccountMove(string From, string To, IReadOnlySet<string> Reasons, string Action, Error WrongState)
{
    public static readonly AccountMove Lock = new(UserStatus.Active, UserStatus.Locked,
        EnforcementRules.SuspendReasons, AuditActions.UserLocked, IdentityErrors.UserNotActive);

    public static readonly AccountMove Unlock = new(UserStatus.Locked, UserStatus.Active,
        EnforcementRules.UnlockReasons, AuditActions.UserUnlocked, IdentityErrors.UserNotLocked);
}

public sealed record AccountChange(Guid UserId, AccountMove Move, EnforcementRequest Request);
