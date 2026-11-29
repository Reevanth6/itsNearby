using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

public sealed record LimitSubjects(string Phone, byte[]? IpHash, string? DeviceId);

/// <summary>
/// Abuse limits for sending codes (01 §1.2, DB-01.1, T-01 SMS pumping), counted from
/// identity.otp_challenges so they hold across API replicas with no extra store (ARC-01.4):
/// - sends per phone (hour and day), per IP and per device, where a challenge and each resend is one send;
/// - phone lockout: after 3 locked challenges in 24 h the phone is blocked for 1 h.
/// Send windows are measured from each challenge's creation (its resends come within a few minutes). The block
/// is measured from the latest locked challenge's expiry: it locked before then, so the block is never shorter
/// than 1 h.
/// </summary>
public sealed class OtpLimits(IClock clock, OtpOptions options)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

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
    /// 0 when another send is allowed, otherwise seconds until the oldest send in a full window ages out or the
    /// phone block ends.
    /// </summary>
    public async Task<int> SecondsUntilAllowedAsync(DbScope scope, LimitSubjects subjects, CancellationToken ct)
    {
        var now = clock.UtcNow;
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
              max(expires_at) FILTER (WHERE phone_e164 = @phone AND status = @lockedStatus) AS phoneLatestLocked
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
            Wait(new Window(usage.PhoneLockedCount, options.LockedChallengesBeforeBlock, usage.PhoneLatestLocked,
                TimeSpan.FromMinutes(options.PhoneBlockMinutes)), now)
        }.Max();
    }

    /// <summary>Seconds until the window's anchor (oldest send, or latest lock) plus its length has passed.</summary>
    private static int Wait(Window window, DateTimeOffset now)
    {
        if (window.Used < window.Limit) return 0;
        // A full window always has an anchor (limits are > 0, and every counted row has a created_at).
        var openAt = new DateTimeOffset(window.AnchorUtc.GetValueOrDefault(), TimeSpan.Zero) + window.Length;
        return (int)Math.Ceiling((openAt - now).TotalSeconds);
    }

    private sealed record Window(long Used, int Limit, DateTime? AnchorUtc, TimeSpan Length);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record SendUsage(
        long PhoneHourSends, DateTime? PhoneHourOldest, long PhoneDaySends, DateTime? PhoneDayOldest,
        long IpHourSends, DateTime? IpHourOldest, long DeviceHourSends, DateTime? DeviceHourOldest,
        long PhoneLockedCount, DateTime? PhoneLatestLocked);
}
