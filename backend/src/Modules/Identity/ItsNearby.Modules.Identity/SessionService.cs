using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

public sealed record SessionClient(string ClientType, string? DeviceId, byte[]? IpHash, string? UserAgent);

/// <summary>
/// Sessions (ID-X1, DB-01.2): issue on sign-in, rotate on refresh, revoke on logout. Each refresh creates a
/// new session row in the same family and marks the old one ROTATED; presenting a ROTATED token again
/// means it was stolen or replayed, so the whole family is revoked (T-02 account takeover).
/// </summary>
public sealed class SessionService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    AccessTokens accessTokens, SessionOptions options, IAuditLog audit, IAuditActors actors,
    IProviderOnboarding onboarding)
{
    private const string RotatedReason = "ROTATED";
    private const string ReuseReason = "REFRESH_REUSE";
    private const string LogoutReason = "LOGOUT";
    private const string RemoteSignOutReason = "SIGNED_OUT_FROM_SESSION_LIST";

    /// <summary>API-10.11 list cap: far above a real user's devices, and the query stays bounded.</summary>
    public const int MaxListedSessions = 50;

    /// <summary>Starts a new refresh family (sign-in), inside the caller's transaction.</summary>
    public Task<SignedIn> StartAsync(DbScope scope, UserRow user, SessionClient client, bool isNewUser,
        CancellationToken ct) =>
        IssueAsync(scope, new SessionSeed(user, client, ids.NewId(), clock.UtcNow, isNewUser), ct);

    public async Task<Outcome<SignedIn>> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        await LockUserOfAsync(scope, refreshToken, ct);
        var session = await FindByRefreshTokenAsync(scope, refreshToken, ct);
        var now = clock.UtcNow;
        if (session is null) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        if (session.RevokeReason == RotatedReason)
        {
            await RevokeAsync(scope, "refresh_family_id = @familyId",
                new { familyId = session.RefreshFamilyId, now, reason = ReuseReason }, ct);
            // DEC-038: a reused refresh token is a security event (05 T-02); the actor is the account, the IP the
            // presenter's.
            await AuditRevokedAsync(scope, session.UserId, session.RefreshFamilyId, ReuseReason, ct);
            await transaction.CommitAsync(ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        }
        if (!IsRefreshable(session, now)) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);

        await RevokeAsync(scope, "id = @sessionId", new { sessionId = session.Id, now, reason = RotatedReason }, ct);
        var user = new UserRow(session.UserId, session.Phone, session.DisplayName, session.PreferredLocale,
            session.UserStatus);
        var client = new SessionClient(session.ClientType, session.DeviceId, session.IpHash, session.UserAgent);
        // ST-091 (architect §9): a refresh keeps the staff verification; its 12 h still count from the verify.
        var signedIn = await IssueAsync(scope,
            new SessionSeed(user, client, session.RefreshFamilyId, session.FamilyStartedAt, IsNewUser: false)
            {
                StaffVerifiedAt = session.StaffVerifiedAtUtc, StaffSeenAt = session.StaffSeenAtUtc
            }, ct);
        await transaction.CommitAsync(ct);
        return Outcome<SignedIn>.Ok(signedIn);
    }

    /// <summary>
    /// API-10.5: signs this device out, or every device of the user. A device is its refresh family: a refresh may have
    /// ended the caller's own session and gone on with the next one (BUG-080). Ending every device needs a device
    /// that is still signed in: an access token outlives its session by up to 15 minutes, and a device the person has
    /// just removed must not sign their others out (security scan 2026-12-26). It may end itself: nothing changes.
    /// </summary>
    public async Task<Outcome<bool>> LogoutAsync(SignedInSession caller, bool isAllDevices, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        await UserAccounts.LockAsync(scope, caller.UserId, ct);
        var familyId = await SignedInFamilyOfAsync(scope, caller, ct);
        if (isAllDevices && familyId is null) return Outcome<bool>.Fail(IdentityErrors.SessionInvalid);
        var whereClause = isAllDevices ? "user_id = @userId" : "refresh_family_id = @familyId AND user_id = @userId";
        await RevokeAsync(scope, whereClause,
            new { userId = caller.UserId, familyId, now = clock.UtcNow, reason = LogoutReason }, ct);
        await transaction.CommitAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    /// <summary>
    /// API-10.11: the user's signed-in sessions, one per refresh family (its live row), most recent activity first,
    /// at most <see cref="MaxListedSessions"/> (API-01.4 page envelope; nextCursor stays null). The caller's own
    /// session must be live, so a logged-out access token gets 401, not a list.
    /// </summary>
    public async Task<Outcome<Page<SessionDto>>> ListAsync(SignedInSession caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        if (await UserAccounts.LiveSessionAsync(scope, caller, ct) is null)
            return Outcome<Page<SessionDto>>.Fail(IdentityErrors.SessionInvalid);
        var families = await connection.QueryAsync<ListedSession>(new CommandDefinition("""
            SELECT s.refresh_family_id AS id, s.client_type AS clientType,
                   coalesce(s.last_seen_at, s.created_at) AS lastSeenAtUtc,
                   s.refresh_family_id = c.refresh_family_id AS current
            FROM identity.sessions s JOIN identity.sessions c ON c.id = @sessionId
            WHERE s.user_id = @userId AND s.revoked_at IS NULL AND s.refresh_expires_at > @now
            ORDER BY lastSeenAtUtc DESC, s.id DESC
            LIMIT @limit
            """, new
        {
            userId = caller.UserId, sessionId = caller.SessionId, now = clock.UtcNow, limit = MaxListedSessions
        }, transaction, cancellationToken: ct));
        var items = families
            .Select(family => new SessionDto(family.Id, family.ClientType, family.LastSeenAt, family.Current))
            .ToList();
        return Outcome<Page<SessionDto>>.Ok(new Page<SessionDto>(items, NextCursor: null));
    }

    /// <summary>
    /// API-10.11 DELETE: signs one session family out (every row of it, so its refresh token stops working).
    /// Another user's family, or one already signed out, is 404 (API-04.2: never reveal other users' ids).
    /// </summary>
    public async Task<Outcome<bool>> SignOutSessionFamilyAsync(SignedInSession caller, Guid refreshFamilyId,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        await UserAccounts.LockAsync(scope, caller.UserId, ct);
        if (await SignedInFamilyOfAsync(scope, caller, ct) is null)
            return Outcome<bool>.Fail(IdentityErrors.SessionInvalid);
        var revoked = await RevokeAsync(scope, "refresh_family_id = @refreshFamilyId AND user_id = @userId",
            new { refreshFamilyId, userId = caller.UserId, now = clock.UtcNow, reason = RemoteSignOutReason }, ct);
        if (revoked > 0) await AuditRevokedAsync(scope, caller.UserId, refreshFamilyId, RemoteSignOutReason, ct);
        await transaction.CommitAsync(ct);
        return revoked == 0 ? Outcome<bool>.Fail(IdentityErrors.SessionNotFound) : Outcome<bool>.Ok(true);
    }

    /// <summary>Not revoked, within the 30-day sliding expiry and the 90-day family cap, user still active.</summary>
    private bool IsRefreshable(RefreshableSession session, DateTimeOffset now) =>
        session.RevokedAtUtc is null && session.RefreshExpiresAt > now && session.UserStatus == UserStatus.Active
        && session.FamilyStartedAt.AddDays(options.RefreshAbsoluteDays) > now;

    private async Task<SignedIn> IssueAsync(DbScope scope, SessionSeed seed, CancellationToken ct)
    {
        var sessionId = ids.NewId();
        var now = clock.UtcNow;
        var accessExpiresAt = now.AddMinutes(options.AccessTokenMinutes);
        var slidingExpiry = now.AddDays(options.RefreshSlidingDays);
        var absoluteExpiry = seed.FamilyStartedAt.AddDays(options.RefreshAbsoluteDays);
        var refreshExpiresAt = slidingExpiry < absoluteExpiry ? slidingExpiry : absoluteExpiry;
        var accessToken = accessTokens.Create(seed.User.Id, sessionId, now, accessExpiresAt);
        var refreshToken = SecretHasher.NewOpaqueToken();

        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.sessions
              (id, user_id, access_token_hash, refresh_token_hash, refresh_family_id, family_started_at, client_type,
               device_id, ip_hash, user_agent, access_expires_at, refresh_expires_at, last_seen_at, created_at,
               staff_verified_at, staff_seen_at)
            VALUES (@sessionId, @userId, @accessHash, @refreshHash, @familyId, @familyStartedAt, @clientType,
                    @deviceId, @ipHash, @userAgent, @accessExpiresAt, @refreshExpiresAt, @now, @now,
                    @staffVerifiedAt, @staffSeenAt)
            """, new
        {
            sessionId,
            userId = seed.User.Id,
            accessHash = SecretHasher.HashToken(accessToken),
            refreshHash = SecretHasher.HashToken(refreshToken),
            familyId = seed.FamilyId,
            familyStartedAt = seed.FamilyStartedAt,
            clientType = seed.Client.ClientType,
            deviceId = seed.Client.DeviceId,
            ipHash = seed.Client.IpHash,
            userAgent = seed.Client.UserAgent,
            accessExpiresAt,
            refreshExpiresAt,
            now,
            staffVerifiedAt = seed.StaffVerifiedAt,
            staffSeenAt = seed.StaffSeenAt
        }, scope.Transaction, cancellationToken: ct));

        return new SignedIn(accessToken, accessExpiresAt, refreshToken, refreshExpiresAt,
            await UserAccounts.MeAsync(scope.Connection, scope.Transaction, seed.User, onboarding, ct),
            seed.IsNewUser);
    }

    /// <summary>
    /// The refresh family of the caller's session while the device is signed in: a refresh since then doesn't matter,
    /// as the family's newer session is live. Null once the family has ended, for another user's session and for an
    /// account that isn't active.
    /// </summary>
    private static Task<Guid?> SignedInFamilyOfAsync(DbScope scope, SignedInSession caller, CancellationToken ct) =>
        scope.Connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
            SELECT live.refresh_family_id
            FROM identity.sessions own JOIN identity.sessions live ON live.refresh_family_id = own.refresh_family_id
              JOIN identity.users u ON u.id = own.user_id
            WHERE own.id = @SessionId AND own.user_id = @UserId AND live.revoked_at IS NULL AND u.status = @active
            """, new { caller.SessionId, caller.UserId, active = UserStatus.Active }, scope.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// Holds the row of the token's user before the session is read, so a refresh and whatever ends the user's
    /// sessions come one after the other (BUG-080): a sign-out can't miss the session that a refresh is adding, and a
    /// refresh reads the status a lock left. No row for an unknown token.
    /// </summary>
    private static Task LockUserOfAsync(DbScope scope, string refreshToken, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            SELECT 1 FROM identity.users
            WHERE id = (SELECT user_id FROM identity.sessions WHERE refresh_token_hash = @refreshHash)
            FOR NO KEY UPDATE
            """, new { refreshHash = SecretHasher.HashToken(refreshToken) }, scope.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// The token's session, locked, with its family's start for the 90-day cap (ID-X1). Every row stores that start,
    /// because the purge deletes a long family's first rows (BUG-014). Rows written by the release before migration
    /// 0028 have none and count from their created_at (ARC-08.4). That release can also add one to a family whose
    /// other rows have the start, so the earliest of the whole family counts, not the session's own.
    /// </summary>
    private static Task<RefreshableSession?> FindByRefreshTokenAsync(DbScope scope, string refreshToken,
        CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<RefreshableSession>(new CommandDefinition("""
            SELECT s.id, s.user_id AS userId, s.refresh_family_id AS refreshFamilyId, s.client_type AS clientType,
                   s.device_id AS deviceId, s.ip_hash AS ipHash, s.user_agent AS userAgent,
                   s.refresh_expires_at AS refreshExpiresAtUtc, s.revoked_at AS revokedAtUtc,
                   s.revoke_reason AS revokeReason, s.staff_verified_at AS staffVerifiedAtUtc,
                   s.staff_seen_at AS staffSeenAtUtc,
                   (SELECT min(coalesce(f.family_started_at, f.created_at)) FROM identity.sessions f
                    WHERE f.refresh_family_id = s.refresh_family_id) AS familyStartedAtUtc,
                   u.phone_e164 AS phone, u.display_name AS displayName, u.preferred_locale AS preferredLocale,
                   u.status AS userStatus
            FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE s.refresh_token_hash = @refreshHash
            FOR UPDATE OF s
            """, new { refreshHash = SecretHasher.HashToken(refreshToken) }, scope.Transaction,
            cancellationToken: ct));

    /// <summary>Revokes the live sessions matching whereClause; returns how many were revoked.</summary>
    /// <remarks>whereClause is one of the fixed SQL fragments in this class, never user input.</remarks>
    private static Task<int> RevokeAsync(DbScope scope, string whereClause, object parameters, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE identity.sessions SET revoked_at = @now, revoke_reason = @reason
            WHERE {whereClause} AND revoked_at IS NULL
            """, parameters, scope.Transaction, cancellationToken: ct));

    private sealed record SessionSeed(UserRow User, SessionClient Client, Guid FamilyId,
        DateTimeOffset FamilyStartedAt, bool IsNewUser)
    {
        /// <summary>ST-091: null on a sign-in, copied from the old row on a refresh.</summary>
        public DateTime? StaffVerifiedAt { get; init; }

        public DateTime? StaffSeenAt { get; init; }
    }

    private sealed record ListedSession(Guid Id, string ClientType, DateTime LastSeenAtUtc, bool Current)
    {
        public DateTimeOffset LastSeenAt => new(LastSeenAtUtc, TimeSpan.Zero);
    }

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record RefreshableSession(Guid Id, Guid UserId, Guid RefreshFamilyId, string ClientType,
        string? DeviceId, byte[]? IpHash, string? UserAgent, DateTime RefreshExpiresAtUtc, DateTime? RevokedAtUtc,
        string? RevokeReason, DateTime? StaffVerifiedAtUtc, DateTime? StaffSeenAtUtc, DateTime FamilyStartedAtUtc,
        string Phone, string? DisplayName, string PreferredLocale, string UserStatus)
    {
        public DateTimeOffset RefreshExpiresAt => new(RefreshExpiresAtUtc, TimeSpan.Zero);
        public DateTimeOffset FamilyStartedAt => new(FamilyStartedAtUtc, TimeSpan.Zero);
    }

    /// <summary>ARC-05.1, DEC-038: a session family revoked, audited in the revoking transaction.</summary>
    private Task AuditRevokedAsync(DbScope scope, Guid userId, Guid refreshFamilyId, string reason,
        CancellationToken ct) =>
        audit.WriteAsync(scope.Connection, scope.Transaction, new AuditEntry(AuditActions.SessionRevoked,
            AuditCategories.Security, AuditTargets.SessionFamily, refreshFamilyId, actors.CurrentUser(userId),
            actors.CurrentCorrelationId())
        { ReasonCode = reason }, ct);
}
