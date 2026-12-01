using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

public sealed record LimitSubjects(string Phone, byte[]? IpHash, string? DeviceId);

/// <summary>
/// Abuse limits for sending codes (01 §1.2, DB-01.1, T-01 SMS pumping), counted from
/// identity.otp_challenges so they hold across API replicas with no extra store (ARC-01.4):
/// - sends per phone (hour and day), per IP and per device, where a challenge and each resend is one send;
/// - phone lockout: after 3 locked challenges in 24 h the phone is blocked for 1 h;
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
        var usage = await scope.Connection.QuerySingleAsync<SendUsage>(new CommandDefinition("""
            SELECT
              coalesce(sum(1 + resend_count) FILTER (WHERE phone_e164 = @phone AND created_at > @hourAgo), 0)
                AS phoneHourSends,
              min(created_at) FILTER (WHERE phone_e164 = @phone AND created_at > @hourAgo) AS phoneHourOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE phone_e164 = @phone), 0) AS phoneDaySends,
              min(created_at) FILTER (WHERE phone_e164 = @phone) AS phoneDayOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo), 0)
                AS ipHourSends,
              min(created_at) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo) AS ipHourOldest,
              coalesce(sum(1 + resend_count) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo), 0)
                AS deviceHourSends,
              min(created_at) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo) AS deviceHourOldest,
              count(*) FILTER (WHERE phone_e164 = @phone AND status = @lockedStatus) AS phoneLockedCount,
              max(locked_at) FILTER (WHERE phone_e164 = @phone AND status = @lockedStatus) AS phoneLatestLockedAt
            FROM identity.otp_challenges
            WHERE created_at > @dayAgo
              AND (phone_e164 = @phone OR ip_hash = @ipHash OR device_id = @deviceId)
            """, new
        {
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
