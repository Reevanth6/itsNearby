using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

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
        scope.Connection.QuerySingleOrDefaultAsync<LiveSession>(new CommandDefinition("""
            SELECT u.phone_e164 AS phone, s.client_type AS clientType
            FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE s.id = @sessionId AND s.user_id = @userId AND s.revoked_at IS NULL AND u.status = @active
            """, new { sessionId = caller.SessionId, userId = caller.UserId, active = UserStatus.Active },
            scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// MeDto (API-10.7). Roles and provider access come from role assignments, which arrive with provider claims
    /// (ST-050); until then every user is a customer.
    /// </summary>
    public static MeDto ToMe(UserRow user) =>
        new(user.Id, PhoneNumbers.Mask(user.Phone), user.DisplayName, user.PreferredLocale, Roles: [],
            HasProviderAccess: false);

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
