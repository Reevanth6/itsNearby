using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Authorization;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// ST-091 (design §5, DEC-040): a staff endpoint also needs this session verified with TOTP in the last
/// <see cref="StaffFactorOptions.VerifiedHours"/> and used in the last <see cref="StaffFactorOptions.IdleMinutes"/>,
/// with the factor still ACTIVE, and verified with that factor: a code from a revoked one, typed before the new one
/// was confirmed, verifies nothing. Read on every request, like the role, so a revoked factor ends staff access at once
/// on every replica.
/// </summary>
public sealed class StaffFactorRequirement : IAuthorizationRequirement;

public sealed class StaffFactorHandler(IDbConnectionFactory database, StaffFactorOptions options, IClock clock)
    : AuthorizationHandler<StaffFactorRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        StaffFactorRequirement requirement)
    {
        if (Callers.Read(context.User) is not { } caller) return;
        var now = clock.UtcNow.UtcDateTime;
        var isVerified = await CancellableAuthorization.CheckAsync(context.Resource, database,
            async (connection, ct) =>
            {
                var isLive = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                    SELECT EXISTS (
                      SELECT 1 FROM identity.sessions session
                      WHERE session.id = @SessionId AND session.user_id = @UserId
                        AND session.staff_verified_at > @verifiedSince AND session.staff_seen_at > @seenSince
                        AND EXISTS (SELECT 1 FROM identity.staff_factors factor
                                    WHERE factor.user_id = session.user_id AND factor.status = 'ACTIVE'
                                      AND factor.confirmed_at <= session.staff_verified_at))
                    """, new
                {
                    caller.SessionId, caller.UserId, verifiedSince = now.AddHours(-options.VerifiedHours),
                    seenSince = now.AddMinutes(-options.IdleMinutes)
                }, cancellationToken: ct));
                if (isLive) await MarkSeenAsync(connection, caller.SessionId, now, ct);
                return isLive;
            });
        if (isVerified) context.Succeed(requirement);
    }

    /// <summary>
    /// The idle clock (architect §9): one statement outside any transaction, at most once a minute, so it holds no
    /// lock a refresh or sign-out of the same session waits on. Two replicas doing it at once is harmless.
    /// </summary>
    private static Task MarkSeenAsync(Npgsql.NpgsqlConnection connection, Guid sessionId, DateTime now,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            UPDATE identity.sessions SET staff_seen_at = @now
            WHERE id = @sessionId AND staff_seen_at < @now - interval '1 minute'
            """, new { sessionId, now }, cancellationToken: ct));
}
