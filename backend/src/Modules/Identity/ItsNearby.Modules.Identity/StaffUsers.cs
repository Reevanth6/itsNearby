using Dapper;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Identity;

/// <summary>API-90.15's body: the whole number, in a body so that it reaches no address or log.</summary>
public sealed record FindUserRequest(string? Phone);

/// <summary>The account of exactly that number, or null.</summary>
public sealed record FoundUserDto(StaffUserDto? User);

/// <summary>
/// A business the person has a part in. <c>IsOwnerRoleMissing</c>: their claim was approved, nobody owns the business
/// and they never did, as when their account was locked at the grant (ROLE_GRANT_SKIPPED). Unlocking gives the role.
/// </summary>
public sealed record StaffUserBusinessDto(Guid Id, string Name, string OperationalStatus, IReadOnlyList<string> Roles,
    bool IsCreator, string? ClaimStatus, bool IsOwnerRoleMissing);

/// <summary>A person as an admin sees them (SCR-AD-14): the phone masked, always.</summary>
public sealed record StaffUserDto(Guid Id, string MaskedPhone, string Status, bool IsStaff, DateTimeOffset CreatedAt,
    AccountLockDto? Lock, IReadOnlyList<StaffUserBusinessDto> Businesses);

/// <summary>Why staff locked the account and when, for the next admin; null when it isn't locked.</summary>
public sealed record AccountLockDto(string? ReasonCode, string? Note, DateTimeOffset At);

public sealed record UserStatusDto(Guid Id, string Status);

/// <summary>How many phone look-ups one admin may make (ST-081 design §3); provisional.</summary>
public sealed class StaffUserLookupOptions
{
    public const string Section = "Identity:StaffUserLookup";

    /// <summary>What the limit counts over; the look-ups' rows are kept at least this long.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    public int PerHour { get; set; } = 60;

    public static StaffUserLookupOptions From(IConfiguration configuration)
    {
        var options = configuration.GetSection(Section).Get<StaffUserLookupOptions>() ?? new StaffUserLookupOptions();
        return options.PerHour > 0
            ? options
            : throw new InvalidOperationException($"{Section}:PerHour must be greater than 0.");
    }
}

/// <summary>What <see cref="StaffUserWriter"/> needs (CS-13).</summary>
public sealed record StaffUserDependencies(IIdGenerator Ids, IClock Clock, StaffUserLookupOptions Options);

/// <summary>What it records, and who did it.</summary>
public sealed record StaffUserRecorders(IAuditLog Audit, IAuditActors Actors);

/// <summary>A person's page and the conflict of interest (ST-081 design §2, §3).</summary>
public sealed class StaffUserReader(IStaffQueries staff, IUserBusinesses businesses, IAuditReads audits)
{
    private const string ApprovedClaim = "APPROVED";

    public async Task<Outcome<StaffUserDto>> ReadAsync(DbScope scope, Guid caller, Guid userId, CancellationToken ct)
    {
        var person = (await staff.SummariesAsync(scope.Connection, scope.Transaction, [userId], ct)).SingleOrDefault();
        if (person is null) return Outcome<StaffUserDto>.Fail(IdentityErrors.UserNotFound);
        var parts = await PartsAsync(scope, userId, ct);
        if (await IsTiedAsync(scope, caller, userId, parts, ct))
            return Outcome<StaffUserDto>.Fail(IdentityErrors.UserConflictOfInterest);
        var roles = parts.Roles;
        var ties = parts.Ties.ToDictionary(tie => tie.BusinessId);
        var rolesByBusiness = roles.Where(role => role.BusinessId is not null)
            .ToLookup(role => role.BusinessId!.Value, role => role.Role);
        var named = await businesses.SummariesAsync(scope.Connection, scope.Transaction,
            ties.Keys.Union(rolesByBusiness.Select(group => group.Key)).ToList(), ct);
        var missing = await MissingOwnershipsAsync(scope, userId, parts.Ties, ct);
        return Outcome<StaffUserDto>.Ok(new StaffUserDto(person.Id, person.MaskedPhone, person.Status,
            IsStaff: roles.Any(role => role.BusinessId is null), person.CreatedAt,
            await LockOfAsync(scope, person, ct),
            named.Select(business => PartOf(business, ties.GetValueOrDefault(business.Id),
                rolesByBusiness[business.Id].Distinct().ToList(), missing.Contains(business.Id))).ToList()));
    }

    private static StaffUserBusinessDto PartOf(BusinessSummary business, UserBusinessTie? tie,
        IReadOnlyList<string> roles, bool isOwnerRoleMissing) =>
        new(business.Id, business.Name, business.OperationalStatus, roles, tie is { IsCreator: true },
            tie?.ClaimStatus, isOwnerRoleMissing);

    private async Task<AccountLockDto?> LockOfAsync(DbScope scope, StaffUserSummary person, CancellationToken ct) =>
        person.Status != UserStatus.Locked
            ? null
            : await LatestLockAsync(scope, person.Id, ct);

    /// <summary>The staff's reason for the latest lock; null when none was recorded.</summary>
    public async Task<string?> LockReasonAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        (await LatestLockAsync(scope, userId, ct))?.ReasonCode;

    private async Task<AccountLockDto?> LatestLockAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        (await audits.LatestAsync(scope.Connection, scope.Transaction, AuditActions.UserLocked, [userId], ct))
        .Select(reason => new AccountLockDto(reason.ReasonCode, reason.Note, reason.At)).FirstOrDefault();

    /// <summary>
    /// The verified businesses whose approved claim is this person's and that nobody owns, and this person never did:
    /// an owner whose role was taken away isn't given it back.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> MissingOwnershipsAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        await MissingOwnershipsAsync(scope, userId,
            await businesses.TiesAsync(scope.Connection, scope.Transaction, userId, ct), ct);

    private static async Task<IReadOnlySet<Guid>> MissingOwnershipsAsync(DbScope scope, Guid userId,
        IReadOnlyList<UserBusinessTie> ties, CancellationToken ct) =>
        (await scope.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT approved.id FROM unnest(@approved) AS approved(id)
            WHERE NOT EXISTS (SELECT 1 FROM identity.role_assignments assignment
                              WHERE assignment.business_id = approved.id AND assignment.role = @owner
                                AND (assignment.status = @active OR assignment.user_id = @userId))
            """, new
        {
            approved = ties.Where(tie => tie is { IsVerified: true, ClaimStatus: ApprovedClaim })
                .Select(tie => tie.BusinessId).ToArray(),
            owner = BusinessRoles.Owner, active = RoleAssignmentStatus.Active, userId
        }, scope.Transaction, cancellationToken: ct))).ToHashSet();

    /// <summary>Themself, another PLATFORM_ADMIN (ops commands do that), or anyone sharing a business.</summary>
    public async Task<bool> IsTiedAsync(DbScope scope, Guid caller, Guid userId, CancellationToken ct) =>
        await IsTiedAsync(scope, caller, userId, await PartsAsync(scope, userId, ct), ct);

    private async Task<bool> IsTiedAsync(DbScope scope, Guid caller, Guid userId, UserParts parts,
        CancellationToken ct) =>
        caller == userId
        || parts.Roles.Any(role => role.BusinessId is null && role.Role == StaffAccess.PlatformAdmin)
        || (await PartsAsync(scope, caller, ct)).BusinessIds().Overlaps(parts.BusinessIds());

    private async Task<UserParts> PartsAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        new(await UserAccounts.RolesAsync(scope.Connection, scope.Transaction, userId, ct),
            await businesses.TiesAsync(scope.Connection, scope.Transaction, userId, ct),
            (await scope.Connection.QueryAsync<Guid>(new CommandDefinition("""
                SELECT DISTINCT business_id FROM identity.role_assignments
                WHERE user_id = @userId AND business_id IS NOT NULL
                """, new { userId }, scope.Transaction, cancellationToken: ct))).ToList());

    /// <summary>
    /// A person's ACTIVE roles, the businesses they created or claimed, and those they hold or ever held a role on: a
    /// role that ended yesterday is still a shared business (J10).
    /// </summary>
    private sealed record UserParts(IReadOnlyList<RoleDto> Roles, IReadOnlyList<UserBusinessTie> Ties,
        IReadOnlyList<Guid> EverHeldOn)
    {
        public HashSet<Guid> BusinessIds() => [.. EverHeldOn, .. Ties.Select(tie => tie.BusinessId)];
    }
}

/// <summary>The look-up's count and audit row, and an account's move, each in the caller's transaction.</summary>
public sealed class StaffUserWriter(StaffUserDependencies dependencies, StaffUserRecorders recorders)
{
    /// <summary>
    /// Null while the admin has look-ups left this hour, else how long to wait. One admin's look-ups take turns
    /// under a lock until the commit, on every replica (CS-46), so two at once can't both be the last.
    /// </summary>
    public async Task<int?> LookupWaitSecondsAsync(DbScope scope, Guid caller, CancellationToken ct)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(hashtextextended('identity.staff-user-lookup:' || @caller::text, 0))",
            new { caller }, scope.Transaction, cancellationToken: ct));
        var now = dependencies.Clock.UtcNow;
        var (count, oldest) = await scope.Connection.QuerySingleAsync<(int Count, DateTime? Oldest)>(
            new CommandDefinition("""
                SELECT count(*)::int, min(looked_up_at) FROM identity.staff_user_lookups
                WHERE staff_user_id = @caller AND looked_up_at > @since
                """, new { caller, since = now - StaffUserLookupOptions.Window },
                scope.Transaction, cancellationToken: ct));
        // The limit is at least 1, so a full hour has an oldest look-up.
        return count < dependencies.Options.PerHour
            ? null
            : (int)Math.Ceiling((oldest!.Value + StaffUserLookupOptions.Window - now.UtcDateTime).TotalSeconds);
    }

    // How the admin came to the person, in the audit row's `kind`.
    private const string ByPhone = "BY_PHONE";
    private const string ById = "BY_ID";

    /// <summary>Never the number: the person found, or nobody.</summary>
    public async Task RecordLookupAsync(DbScope scope, Guid caller, Guid? foundUserId, CancellationToken ct)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.staff_user_lookups (id, staff_user_id, found_user_id, looked_up_at)
            VALUES (@id, @caller, @foundUserId, @now)
            """, new { id = dependencies.Ids.NewId(), caller, foundUserId, now = dependencies.Clock.UtcNow },
            scope.Transaction, cancellationToken: ct));
        await AuditAsync(scope, new AuditEntry(AuditActions.UserLookedUp, AuditCategories.Privacy, AuditTargets.User,
            foundUserId, ActorOf(caller), recorders.Actors.CurrentCorrelationId())
        {
            Diff = new { kind = ByPhone, count = foundUserId is null ? 0 : 1 }
        }, ct);
    }

    /// <summary>A person's page read by id: a look-up's row, told apart by its kind, as no number was tried.</summary>
    public Task RecordViewAsync(DbScope scope, Guid caller, Guid viewedUserId, CancellationToken ct) =>
        AuditAsync(scope, new AuditEntry(AuditActions.UserLookedUp, AuditCategories.Privacy, AuditTargets.User,
            viewedUserId, ActorOf(caller), recorders.Actors.CurrentCorrelationId())
        {
            Diff = new { kind = ById }
        }, ct);

    /// <summary>The sessions first, then the status, so an unlocked account has none left from before.</summary>
    public async Task MoveAsync(DbScope scope, Guid caller, AccountChange change, CancellationToken ct)
    {
        var ended = await scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.sessions SET revoked_at = @now, revoke_reason = @reason
            WHERE user_id = @UserId AND revoked_at IS NULL
            """, new { now = dependencies.Clock.UtcNow, reason = change.Move.Action, change.UserId },
            scope.Transaction, cancellationToken: ct));
        await scope.Connection.ExecuteAsync(new CommandDefinition(
            "UPDATE identity.users SET status = @To WHERE id = @UserId", new { change.Move.To, change.UserId },
            scope.Transaction, cancellationToken: ct));
        await AuditAsync(scope, new AuditEntry(change.Move.Action, AuditCategories.Security, AuditTargets.User,
            change.UserId, ActorOf(caller), recorders.Actors.CurrentCorrelationId())
        {
            ReasonCode = change.Request.ReasonCode, ReasonText = change.Request.Note!.Trim(),
            Diff = new
            {
                from = change.Move.From, to = change.Move.To, count = ended,
                proofs = change.Request.Proofs?.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            }
        }, ct);
    }

    /// <summary>
    /// ST-081 design §6: an unlocked person's skipped owner roles, as <see cref="OwnerRoleGrant"/> would have given
    /// them. That consumer locks the same user row first, and the unique index lets one of the two insert.
    /// </summary>
    public async Task GrantOwnershipsAsync(DbScope scope, Guid caller, Guid userId,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct)
    {
        foreach (var businessId in businessIds)
        {
            await scope.Connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_by, granted_reason)
                VALUES (@id, @userId, @owner, @businessId, @caller, @reason)
                """, new
            {
                id = dependencies.Ids.NewId(), userId, owner = BusinessRoles.Owner, businessId, caller,
                reason = OwnerRoleGrant.GrantedReason
            }, scope.Transaction, cancellationToken: ct));
            await AuditAsync(scope, new AuditEntry(AuditActions.RoleGranted, AuditCategories.Ownership,
                AuditTargets.User, userId, ActorOf(caller), recorders.Actors.CurrentCorrelationId())
            {
                BusinessId = businessId, ReasonCode = OwnerRoleGrant.GrantedReason,
                Diff = new { role = BusinessRoles.Owner }
            }, ct);
        }
    }

    private AuditActor ActorOf(Guid caller) =>
        recorders.Actors.CurrentUser(caller) with { Role = StaffAccess.PlatformAdmin };

    private Task AuditAsync(DbScope scope, AuditEntry entry, CancellationToken ct) =>
        recorders.Audit.WriteAsync(scope.Connection, scope.Transaction, entry, ct);
}
