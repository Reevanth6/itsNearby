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
/// A business the person has a part in. <c>IsOwnerRoleMissing</c>: their claim was approved and they hold no role
/// there, as when their account wasn't active at the grant (ROLE_GRANT_SKIPPED).
/// </summary>
public sealed record StaffUserBusinessDto(Guid Id, string Name, string OperationalStatus, IReadOnlyList<string> Roles,
    bool IsCreator, string? ClaimStatus, bool IsOwnerRoleMissing);

/// <summary>A person as an admin sees them (SCR-AD-14): the phone masked, always.</summary>
public sealed record StaffUserDto(Guid Id, string MaskedPhone, string Status, bool IsStaff, DateTimeOffset CreatedAt,
    IReadOnlyList<StaffUserBusinessDto> Businesses);

public sealed record UserStatusDto(Guid Id, string Status);

/// <summary>How many phone look-ups one admin may make (ST-081 design §3); provisional.</summary>
public sealed class StaffUserLookupOptions
{
    public const string Section = "Identity:StaffUserLookup";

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
public sealed class StaffUserReader(IStaffQueries staff, IUserBusinesses businesses)
{
    private const string ApprovedClaim = "APPROVED";

    public async Task<Outcome<StaffUserDto>> ReadAsync(DbScope scope, Guid caller, Guid userId, CancellationToken ct)
    {
        var person = (await staff.SummariesAsync(scope.Connection, scope.Transaction, [userId], ct)).SingleOrDefault();
        if (person is null) return Outcome<StaffUserDto>.Fail(IdentityErrors.UserNotFound);
        if (await IsTiedAsync(scope, caller, userId, ct))
            return Outcome<StaffUserDto>.Fail(IdentityErrors.UserConflictOfInterest);
        var roles = await UserAccounts.RolesAsync(scope.Connection, scope.Transaction, userId, ct);
        var ties = (await businesses.TiesAsync(scope.Connection, scope.Transaction, userId, ct))
            .ToDictionary(tie => tie.BusinessId);
        var rolesByBusiness = roles.Where(role => role.BusinessId is not null)
            .ToLookup(role => role.BusinessId!.Value, role => role.Role);
        var named = await businesses.SummariesAsync(scope.Connection, scope.Transaction,
            ties.Keys.Union(rolesByBusiness.Select(group => group.Key)).ToList(), ct);
        return Outcome<StaffUserDto>.Ok(new StaffUserDto(person.Id, person.MaskedPhone, person.Status,
            IsStaff: roles.Any(role => role.BusinessId is null), person.CreatedAt,
            named.Select(business => PartOf(business, ties.GetValueOrDefault(business.Id),
                rolesByBusiness[business.Id].Distinct().ToList())).ToList()));
    }

    private static StaffUserBusinessDto PartOf(BusinessSummary business, UserBusinessTie? tie,
        IReadOnlyList<string> roles) =>
        new(business.Id, business.Name, business.OperationalStatus, roles, tie is { IsCreator: true },
            tie?.ClaimStatus, IsOwnerRoleMissing: tie?.ClaimStatus == ApprovedClaim && roles.Count == 0);

    /// <summary>Themself, another PLATFORM_ADMIN (ops commands do that), or anyone sharing a business.</summary>
    public async Task<bool> IsTiedAsync(DbScope scope, Guid caller, Guid userId, CancellationToken ct) =>
        caller == userId
        || await staff.HoldsRoleAsync(scope.Connection, scope.Transaction, userId, [StaffAccess.PlatformAdmin], ct)
        || (await BusinessIdsAsync(scope, caller, ct)).Overlaps(await BusinessIdsAsync(scope, userId, ct));

    private async Task<HashSet<Guid>> BusinessIdsAsync(DbScope scope, Guid userId, CancellationToken ct) =>
    [
        .. (await UserAccounts.RolesAsync(scope.Connection, scope.Transaction, userId, ct))
            .Select(role => role.BusinessId).OfType<Guid>(),
        .. (await businesses.TiesAsync(scope.Connection, scope.Transaction, userId, ct)).Select(tie => tie.BusinessId)
    ];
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
                """, new { caller, since = now.AddHours(-1) }, scope.Transaction, cancellationToken: ct));
        // The limit is at least 1, so a full hour has an oldest look-up.
        return count < dependencies.Options.PerHour
            ? null
            : (int)Math.Ceiling((oldest!.Value.AddHours(1) - now.UtcDateTime).TotalSeconds);
    }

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
            Diff = new { count = foundUserId is null ? 0 : 1 }
        }, ct);
    }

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
            Diff = new { from = change.Move.From, to = change.Move.To, count = ended }
        }, ct);
    }

    private AuditActor ActorOf(Guid caller) =>
        recorders.Actors.CurrentUser(caller) with { Role = StaffAccess.PlatformAdmin };

    private Task AuditAsync(DbScope scope, AuditEntry entry, CancellationToken ct) =>
        recorders.Audit.WriteAsync(scope.Connection, scope.Transaction, entry, ct);
}
