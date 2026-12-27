using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>Who a code is asked for and from where, and what for: the purpose picks the phone's lane.</summary>
public sealed record LimitSubjects(string Phone, byte[]? IpHash, string? DeviceId, string Purpose);

/// <summary>
/// Abuse limits for sending codes (01 §1.2, DB-01.1, T-01 SMS pumping), counted from
/// identity.otp_challenges so they hold across API replicas with no extra store (ARC-01.4):
/// - sends per phone (hour and day), per IP and per device, where a challenge and each resend is one send;
/// - phone lockout: after 3 locked challenges in 24 h the phone is blocked for 1 h;
/// - a phone's sends and locks are counted in three lanes, each with the whole allowance (security scan 2026-12-26,
///   SR-01): codes asked from a session (step-up and the like), sign-in codes asked from a device that has signed
///   in for this phone before, and every other sign-in code. Anyone may ask for a sign-in code for any number, so
///   without lanes a stranger who knew a number could use up its allowance, or lock it, and keep its owner from
///   signing in or confirming anything. A stranger is only ever in the third lane: the first needs a live session
///   and the second a device id only the owner's device holds;
/// - send-failure pause (DEC-005): after 2 failed sends in a row the phone pauses for 15 min (503, not 429).
/// Send windows are measured from each challenge's creation (its resends come within a few minutes); the block
/// runs 1 h from the moment the latest challenge locked (locked_at).
/// </summary>
public sealed class OtpLimits(IClock clock, OtpOptions options)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <summary>
    /// The longest look-back of the send limits: OTP retention must keep at least this much (T-01). The DEC-005 pause
    /// has no window: older failures still count until the hourly purge removes them (see the DEC-005 edge note).
    /// </summary>
    internal static readonly TimeSpan LongestLookback = Day;

    /// <summary>
    /// Serialises sends per phone, IP and device (always in that order, so two requests never deadlock),
    /// so a burst of concurrent requests can't slip past a limit.
    /// </summary>
    public static async Task LockAsync(DbScope scope, LimitSubjects subjects, CancellationToken ct)
    {
        var lockKeys = new[]
        {
            $"otp-phone:{subjects.Phone}",
            subjects.IpHash is null ? null : $"otp-ip:{Convert.ToHexString(subjects.IpHash)}",
            subjects.DeviceId is null ? null : $"otp-device:{subjects.DeviceId}"
        };
        foreach (var lockKey in lockKeys.OfType<string>())
            await scope.Connection.ExecuteAsync(new CommandDefinition(
                "SELECT pg_advisory_xact_lock(hashtextextended(@lockKey, 0))",
                new { lockKey }, scope.Transaction, cancellationToken: ct));
    }

    /// <summary>
    /// null when another send is allowed; otherwise the refusal to return. A send-failure pause is a provider
    /// problem, so it is 503 dependency_unavailable rather than 429. Both carry Retry-After, and during a pause it
    /// is the longer of the pause and any full limit window, so a client that waits Retry-After is not refused again
    /// by these limits.
    /// </summary>
    public async Task<Outcome<T>?> RefusalAsync<T>(DbScope scope, LimitSubjects subjects, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var pauseSeconds = await SendFailurePauseSecondsAsync(scope, subjects.Phone, now, ct);
        var limitSeconds = await SecondsUntilAllowedAsync(scope, subjects, now, ct);
        if (pauseSeconds > 0) return Outcome<T>.Unavailable(Math.Max(pauseSeconds, limitSeconds));
        return limitSeconds > 0 ? Outcome<T>.RateLimited(limitSeconds) : null;
    }

    private async Task<int> SecondsUntilAllowedAsync(DbScope scope, LimitSubjects subjects, DateTimeOffset now,
        CancellationToken ct)
    {
        // `known`: the devices that have signed in for this phone, as long as a session row of theirs is kept: a
        // signed-out one too, until 30 days after its session's end (IdentityRetention). Read through
        // ux_users_phone_active and ix_sessions_user_device (migration 0078).
        var usage = await scope.Connection.QuerySingleAsync<SendUsage>(new CommandDefinition("""
            WITH known AS (
              SELECT session.device_id
              FROM identity.sessions session JOIN identity.users account ON account.id = session.user_id
              WHERE account.phone_e164 = @phone AND account.status <> @anonymised
                AND session.device_id IS NOT NULL)
            SELECT
              coalesce(sum(1 + resend_count) FILTER (WHERE is_in_lane AND created_at > @hourAgo), 0)
                AS phoneHourSends,
              min(created_at) FILTER (WHERE is_in_lane AND created_at > @hourAgo) AS phoneHourOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE is_in_lane), 0) AS phoneDaySends,
              min(created_at) FILTER (WHERE is_in_lane) AS phoneDayOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo), 0)
                AS ipHourSends,
              min(created_at) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo) AS ipHourOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo), 0)
                AS deviceHourSends,
              min(created_at) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo) AS deviceHourOldest,
              count(*) FILTER (WHERE is_in_lane AND status = @lockedStatus) AS phoneLockedCount,
              max(locked_at) FILTER (WHERE is_in_lane AND status = @lockedStatus) AS phoneLatestLockedAt
            FROM (
              SELECT challenge.created_at, challenge.resend_count, challenge.status, challenge.locked_at,
                     challenge.ip_hash, challenge.device_id,
                     challenge.phone_e164 = @phone AND (challenge.purpose = @login) = @isLogin
                       AND (NOT @isLogin OR coalesce(challenge.device_id IN (SELECT device_id FROM known), false)
                                            = coalesce(@deviceId IN (SELECT device_id FROM known), false))
                       AS is_in_lane
              FROM identity.otp_challenges challenge
              WHERE challenge.created_at > @dayAgo
                AND (challenge.phone_e164 = @phone OR challenge.ip_hash = @ipHash
                     OR challenge.device_id = @deviceId)
            ) sends
            """, new
        {
            login = OtpPurpose.Login,
            anonymised = UserStatus.Anonymised,
            isLogin = subjects.Purpose == OtpPurpose.Login,
            phone = subjects.Phone,
            ipHash = subjects.IpHash,
            deviceId = subjects.DeviceId,
            hourAgo = now - Hour,
            dayAgo = now - Day,
            lockedStatus = OtpStatus.Locked
        }, scope.Transaction, cancellationToken: ct));

        return new[]
        {
            Wait(new Window(usage.PhoneHourSends, options.SendsPerPhonePerHour, usage.PhoneHourOldest, Hour), now),
            Wait(new Window(usage.PhoneDaySends, options.SendsPerPhonePerDay, usage.PhoneDayOldest, Day), now),
            Wait(new Window(usage.IpHourSends, options.SendsPerIpPerHour, usage.IpHourOldest, Hour), now),
            Wait(new Window(usage.DeviceHourSends, options.SendsPerDevicePerHour, usage.DeviceHourOldest, Hour), now),
            Wait(new Window(usage.PhoneLockedCount, options.LockedChallengesBeforeBlock, usage.PhoneLatestLockedAt,
                TimeSpan.FromMinutes(options.PhoneBlockMinutes)), now)
        }.Max();
    }

    /// <summary>
    /// DEC-005: when the phone's latest challenges all failed to send (2 in a row by default), sending pauses until
    /// the pause has passed since the latest attempt, so a broken route doesn't keep taking requests.
    /// </summary>
    private async Task<int> SendFailurePauseSecondsAsync(DbScope scope, string phone, DateTimeOffset now,
        CancellationToken ct)
    {
        var latestSends = (await scope.Connection.QueryAsync<RecentSend>(new CommandDefinition("""
            SELECT status, last_sent_at AS lastSentAtUtc FROM identity.otp_challenges
            WHERE phone_e164 = @phone ORDER BY created_at DESC, id DESC LIMIT @count
            """, new { phone, count = options.SendFailuresBeforePause }, scope.Transaction,
            cancellationToken: ct))).ToList();
        var failedInRow = latestSends.TakeWhile(send => send.Status == OtpStatus.SendFailed).Count();
        var pause = TimeSpan.FromMinutes(options.SendFailurePauseMinutes);
        var latestAttemptUtc = latestSends.FirstOrDefault()?.LastSentAtUtc;
        return Wait(new Window(failedInRow, options.SendFailuresBeforePause, latestAttemptUtc, pause), now);
    }

    /// <summary>
    /// Seconds until the window's anchor (oldest send, latest lock, or latest attempt of a failed-send streak)
    /// plus its length has passed.
    /// </summary>
    private static int Wait(Window window, DateTimeOffset now)
    {
        if (window.Used < window.Limit) return 0;
        // A full window always has an anchor: limits are > 0, every row has created_at and last_sent_at, and
        // every LOCKED row has locked_at.
        var openAt = new DateTimeOffset(window.AnchorUtc.GetValueOrDefault(), TimeSpan.Zero) + window.Length;
        return (int)Math.Ceiling((openAt - now).TotalSeconds);
    }

    private sealed record Window(long Used, int Limit, DateTime? AnchorUtc, TimeSpan Length);

    private sealed record RecentSend(string Status, DateTime LastSentAtUtc);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record SendUsage(
        long PhoneHourSends, DateTime? PhoneHourOldest, long PhoneDaySends, DateTime? PhoneDayOldest,
        long IpHourSends, DateTime? IpHourOldest, long DeviceHourSends, DateTime? DeviceHourOldest,
        long PhoneLockedCount, DateTime? PhoneLatestLockedAt);
}
