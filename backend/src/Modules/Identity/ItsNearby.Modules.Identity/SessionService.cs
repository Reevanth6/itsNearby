using System.Security.Claims;
using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ItsNearby.Modules.Identity;

public static class ClientTypes
{
    public static readonly string[] All = ["WEB", "ANDROID", "IOS"];
}

public static class IdentityClaims
{
    public const string SessionId = "sid";
}

/// <summary>MeDto (API-10.7). Roles arrive with ST-011; until then every user is a customer.</summary>
public sealed record MeDto(Guid Id, string PhoneMasked, string? DisplayName, string PreferredLocale,
    IReadOnlyList<object> Roles, bool HasProviderAccess);

/// <summary>API-10.3/10.4 response (03 §4).</summary>
public sealed record SignedIn(string AccessToken, DateTimeOffset AccessExpiresAt, string RefreshToken,
    DateTimeOffset RefreshExpiresAt, MeDto User, bool IsNewUser);

public sealed record SessionClient(string ClientType, string? DeviceId, byte[]? IpHash, string? UserAgent);

/// <summary>Signs 15-minute JWT access tokens (ADR-08). Stateless; revocation acts on the refresh token.</summary>
public sealed class AccessTokens(SessionOptions options)
{
    private readonly JsonWebTokenHandler _handler = new();

    public SymmetricSecurityKey SigningKey { get; } = new(Encoding.UTF8.GetBytes(options.SigningKey));

    public string Create(Guid userId, Guid sessionId, DateTimeOffset issuedAt, DateTimeOffset expiresAt) =>
        _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity([
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(IdentityClaims.SessionId, sessionId.ToString())
            ]),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
}

/// <summary>
/// Sessions (ID-X1, DB-01.2): issue on sign-in, rotate on refresh, revoke on logout. Each refresh creates a
/// new session row in the same family and marks the old one ROTATED; presenting a ROTATED token again
/// means it was stolen or replayed, so the whole family is revoked (T-02 account takeover).
/// </summary>
public sealed class SessionService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    AccessTokens accessTokens, SessionOptions options)
{
    private const string RotatedReason = "ROTATED";
    private const string ReuseReason = "REFRESH_REUSE";
    private const string LogoutReason = "LOGOUT";

    /// <summary>Starts a new refresh family (sign-in), inside the caller's transaction.</summary>
    public Task<SignedIn> StartAsync(NpgsqlTransaction transaction, UserRow user, SessionClient client,
        bool isNewUser, CancellationToken ct) =>
        IssueAsync(transaction, new SessionSeed(user, client, ids.NewId(), clock.UtcNow), isNewUser, ct);

    public async Task<Outcome<SignedIn>> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(refreshToken)) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var session = await FindByRefreshTokenAsync(transaction, refreshToken, ct);
        var now = clock.UtcNow;
        if (session is null) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        if (session.RevokeReason == RotatedReason)
        {
            await RevokeFamilyAsync(transaction, session.RefreshFamilyId, now, ct);
            await transaction.CommitAsync(ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);
        }
        var familyStartedAt = new DateTimeOffset(session.FamilyStartedAtUtc, TimeSpan.Zero);
        var isUsable = session.RevokedAtUtc is null && session.RefreshExpiresAt > now && session.UserStatus == "ACTIVE"
            && familyStartedAt.AddDays(options.RefreshAbsoluteDays) > now;
        if (!isUsable) return Outcome<SignedIn>.Fail(IdentityErrors.SessionInvalid);

        await RevokeAsync(transaction, "id = @sessionId",
            new { sessionId = session.Id, now, reason = RotatedReason }, ct);
        var user = new UserRow(session.UserId, session.Phone, session.DisplayName, session.PreferredLocale, "ACTIVE");
        var signedIn = await IssueAsync(transaction, new SessionSeed(user,
            new SessionClient(session.ClientType, session.DeviceId, session.IpHash, session.UserAgent),
            session.RefreshFamilyId, familyStartedAt), isNewUser: false, ct);
        await transaction.CommitAsync(ct);
        return Outcome<SignedIn>.Ok(signedIn);
    }

    /// <summary>API-10.5: revokes this session, or every active session of the user.</summary>
    public async Task LogoutAsync(Guid userId, Guid sessionId, bool isAllDevices, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = isAllDevices ? "user_id = @userId" : "id = @sessionId AND user_id = @userId";
        await RevokeAsync(transaction, scope, new { userId, sessionId, now = clock.UtcNow, reason = LogoutReason }, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<SignedIn> IssueAsync(NpgsqlTransaction transaction, SessionSeed seed, bool isNewUser,
        CancellationToken ct)
    {
        var sessionId = ids.NewId();
        var now = clock.UtcNow;
        var accessExpiresAt = now.AddMinutes(options.AccessTokenMinutes);
        var slidingExpiry = now.AddDays(options.RefreshSlidingDays);
        var absoluteExpiry = seed.FamilyStartedAt.AddDays(options.RefreshAbsoluteDays);
        var refreshExpiresAt = slidingExpiry < absoluteExpiry ? slidingExpiry : absoluteExpiry;
        var accessToken = accessTokens.Create(seed.User.Id, sessionId, now, accessExpiresAt);
        var refreshToken = SecretHasher.NewOpaqueToken();

        await transaction.Connection!.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.sessions
              (id, user_id, access_token_hash, refresh_token_hash, refresh_family_id, client_type, device_id,
               ip_hash, user_agent, access_expires_at, refresh_expires_at, last_seen_at, created_at)
            VALUES (@sessionId, @userId, @accessHash, @refreshHash, @familyId, @clientType, @deviceId,
                    @ipHash, @userAgent, @accessExpiresAt, @refreshExpiresAt, @now, @now)
            """, new
        {
            sessionId,
            userId = seed.User.Id,
            accessHash = SecretHasher.HashToken(accessToken),
            refreshHash = SecretHasher.HashToken(refreshToken),
            familyId = seed.FamilyId,
            clientType = seed.Client.ClientType,
            deviceId = seed.Client.DeviceId,
            ipHash = seed.Client.IpHash,
            userAgent = seed.Client.UserAgent,
            accessExpiresAt,
            refreshExpiresAt,
            now
        }, transaction, cancellationToken: ct));

        return new SignedIn(accessToken, accessExpiresAt, refreshToken, refreshExpiresAt, ToMe(seed.User), isNewUser);
    }

    private static MeDto ToMe(UserRow user) =>
        new(user.Id, PhoneNumbers.Mask(user.Phone), user.DisplayName, user.PreferredLocale, [],
            HasProviderAccess: false);

    private static Task<RefreshableSession?> FindByRefreshTokenAsync(NpgsqlTransaction transaction,
        string refreshToken, CancellationToken ct) =>
        transaction.Connection!.QuerySingleOrDefaultAsync<RefreshableSession>(new CommandDefinition("""
            SELECT s.id, s.user_id AS userId, s.refresh_family_id AS refreshFamilyId, s.client_type AS clientType,
                   s.device_id AS deviceId, s.ip_hash AS ipHash, s.user_agent AS userAgent,
                   s.refresh_expires_at AS refreshExpiresAtUtc, s.revoked_at AS revokedAtUtc,
                   s.revoke_reason AS revokeReason,
                   (SELECT min(f.created_at) FROM identity.sessions f
                    WHERE f.refresh_family_id = s.refresh_family_id) AS familyStartedAtUtc,
                   u.phone_e164 AS phone, u.display_name AS displayName, u.preferred_locale AS preferredLocale,
                   u.status AS userStatus
            FROM identity.sessions s JOIN identity.users u ON u.id = s.user_id
            WHERE s.refresh_token_hash = @refreshHash
            FOR UPDATE OF s
            """, new { refreshHash = SecretHasher.HashToken(refreshToken) }, transaction, cancellationToken: ct));

    private static Task RevokeFamilyAsync(NpgsqlTransaction transaction, Guid familyId, DateTimeOffset now,
        CancellationToken ct) =>
        RevokeAsync(transaction, "refresh_family_id = @familyId", new { familyId, now, reason = ReuseReason }, ct);

    // scope is one of the fixed SQL fragments above, never user input.
    private static Task RevokeAsync(NpgsqlTransaction transaction, string scope, object parameters,
        CancellationToken ct) =>
        transaction.Connection!.ExecuteAsync(new CommandDefinition(
            "UPDATE identity.sessions SET revoked_at = @now, revoke_reason = @reason "
            + $"WHERE {scope} AND revoked_at IS NULL",
            parameters, transaction, cancellationToken: ct));

    private sealed record SessionSeed(UserRow User, SessionClient Client, Guid FamilyId,
        DateTimeOffset FamilyStartedAt);

    private sealed record RefreshableSession(Guid Id, Guid UserId, Guid RefreshFamilyId, string ClientType,
        string? DeviceId, byte[]? IpHash, string? UserAgent, DateTime RefreshExpiresAtUtc, DateTime? RevokedAtUtc,
        string? RevokeReason, DateTime FamilyStartedAtUtc, string Phone, string? DisplayName, string PreferredLocale,
        string UserStatus)
    {
        public DateTimeOffset RefreshExpiresAt => new(RefreshExpiresAtUtc, TimeSpan.Zero);
    }
}

public sealed record UserRow(Guid Id, string Phone, string? DisplayName, string PreferredLocale, string Status);
