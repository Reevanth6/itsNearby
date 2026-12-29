using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

public sealed record UserRow(Guid Id, string Phone, string? DisplayName, string PreferredLocale, string Status);

/// <summary>A live session: the account phone and the client the session was started on (WEB, ANDROID, IOS).</summary>
public sealed record LiveSession(string Phone, string ClientType);

/// <summary>
/// Finds or creates the user behind a verified phone (ID-02); a new user emits UserRegistered (EVT-01).
/// </summary>
public sealed class UserAccounts(IIdGenerator ids, IClock clock, OutboxWriter outbox)
{
    private const string UserAggregate = "User";

    /// <summary>
    /// The caller's session while it is the user's, not revoked, and the user is active; else null. The access
    /// token outlives logout by up to 15 minutes, so account endpoints check this instead of trusting the token.
    /// </summary>
    public static Task<LiveSession?> LiveSessionAsync(DbScope scope, SignedInSession caller, CancellationToken ct) =>
        LiveSessionAsync(scope.Connection, scope.Transaction, caller, ct);

    /// <summary>The same check outside a transaction (the gate's <see cref="LiveSessionHandler"/>).</summary>
    public static Task<LiveSession?> LiveSessionAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        SignedInSession caller, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<LiveSession>(new CommandDefinition("""
            SELECT u.phone_e164 AS phone, s.client_type AS clientType
            FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE s.id = @sessionId AND s.user_id = @userId AND s.revoked_at IS NULL AND u.status = @active
            """, new { sessionId = caller.SessionId, userId = caller.UserId, active = UserStatus.Active },
            transaction, cancellationToken: ct));

    /// <summary>
    /// Holds the user's row until the transaction ends: whatever adds or ends sessions beside others takes it before
    /// the sessions' rows (BUG-080, CS-45). <c>NO KEY</c>, so rows that only refer to the user can still be added.
    /// </summary>
    public static Task LockAsync(DbScope scope, Guid userId, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition(
            "SELECT 1 FROM identity.users WHERE id = @userId FOR NO KEY UPDATE", new { userId }, scope.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// MeDto (API-10.7): the user's active role assignments (03 §3.1). Staff roles come from the ops grant until
    /// invitations (DEC-020, ST-102); business roles arrive with provider claims (ST-050), and only those give
    /// provider access (ARC-07.7: the mode switch).
    /// </summary>
    public static MeDto ToMe(UserRow user, IReadOnlyList<RoleDto> roles, bool isProviderOnboarding) =>
        new(user.Id, PhoneNumbers.Mask(user.Phone), user.DisplayName, user.PreferredLocale, roles,
            HasProviderAccess: roles.Any(role => BusinessRoles.All.Contains(role.Role)), isProviderOnboarding);

    /// <summary>
    /// MeDto from the user's roles and Provider's onboarding answer (ARC-07.7.1, through Provider.Contracts:
    /// ARC-02.1), read on the caller's connection and transaction.
    /// </summary>
    public static async Task<MeDto> MeAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        UserRow user, IProviderOnboarding onboarding, CancellationToken ct)
    {
        var roles = await RolesAsync(connection, transaction, user.Id, ct);
        return ToMe(user, roles, await onboarding.IsOnboardingAsync(connection, transaction, user.Id, ct));
    }

    /// <summary>The user's ACTIVE role assignments, in a stable order.</summary>
    public static async Task<IReadOnlyList<RoleDto>> RolesAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid userId, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<RoleRow>(new CommandDefinition("""
            SELECT role, business_id AS businessId, branch_id AS branchId, permissions
            FROM identity.role_assignments
            WHERE user_id = @userId AND status = @active
            ORDER BY role, business_id NULLS FIRST, branch_id NULLS FIRST, id
            """, new { userId, active = RoleAssignmentStatus.Active }, transaction, cancellationToken: ct));
        return rows.Select(row => new RoleDto(row.Role, row.BusinessId, row.BranchId, row.Permissions)).ToList();
    }

    /// <summary>
    /// A class, not a positional record: Dapper matches constructors by field type, and text[] is Array.
    /// </summary>
    private sealed class RoleRow
    {
        public required string Role { get; init; }
        public Guid? BusinessId { get; init; }
        public Guid? BranchId { get; init; }
        public required string[] Permissions { get; init; }
    }

    public async Task<(UserRow User, bool IsNewUser)> SignInAsync(DbScope scope, string phone, Guid correlationId,
        CancellationToken ct)
    {
        var now = clock.UtcNow;
        // One live user per phone (ux_users_phone_active); ON CONFLICT covers two first sign-ins racing.
        var createdId = await scope.Connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            INSERT INTO identity.users (id, phone_e164, phone_verified_at, last_login_at)
            VALUES (@id, @phone, @now, @now)
            ON CONFLICT (phone_e164) WHERE status <> 'ANONYMISED' DO NOTHING
            RETURNING id
            """, new { id = ids.NewId(), phone, now }, scope.Transaction, cancellationToken: ct));
        var user = await scope.Connection.QuerySingleAsync<UserRow>(new CommandDefinition("""
            UPDATE identity.users SET last_login_at = @now, phone_verified_at = coalesce(phone_verified_at, @now)
            WHERE phone_e164 = @phone AND status <> 'ANONYMISED'
            RETURNING id, phone_e164 AS phone, display_name AS displayName, preferred_locale AS preferredLocale, status
            """, new { phone, now }, scope.Transaction, cancellationToken: ct));

        var isNewUser = createdId is not null;
        if (isNewUser)
            await outbox.WriteAsync(scope.Connection, scope.Transaction, IdentityEvents.UserRegistered, UserAggregate,
                user.Id, new UserRegisteredPayload(user.Id, user.PreferredLocale), correlationId, actorUserId: user.Id);
        return (user, isNewUser);
    }
}
