using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

public sealed record LimitSubjects(string Phone, byte[]? IpHash, string? DeviceId);

/// <summary>
/// Challenge limits per phone (hour and day), per IP and per device (DB-01.1, T-01 SMS pumping). Counted
/// from identity.otp_challenges, so they hold across API replicas with no extra store (ARC-01.4).
/// </summary>
public sealed class OtpLimits(IClock clock, OtpOptions options)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <summary>Serialises challenge creation per phone, so concurrent requests can't slip past the limit.</summary>
    public static Task LockPhoneAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string phone,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(hashtextextended('otp:' || @phone, 0))",
            new { phone }, transaction, cancellationToken: ct));

    /// <summary>
    /// 0 when a new challenge is allowed, otherwise seconds until the oldest one in a full window ages out.
    /// </summary>
    public async Task<int> SecondsUntilAllowedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        LimitSubjects subjects, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var windows = await connection.QuerySingleAsync<LimitWindows>(new CommandDefinition("""
            SELECT
              count(*) FILTER (WHERE phone_e164 = @phone AND created_at > @hourAgo) AS phoneHourCount,
              min(created_at) FILTER (WHERE phone_e164 = @phone AND created_at > @hourAgo) AS phoneHourOldest,
              count(*) FILTER (WHERE phone_e164 = @phone) AS phoneDayCount,
              min(created_at) FILTER (WHERE phone_e164 = @phone) AS phoneDayOldest,
              count(*) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo) AS ipHourCount,
              min(created_at) FILTER (WHERE ip_hash = @ipHash AND created_at > @hourAgo) AS ipHourOldest,
              count(*) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo) AS deviceHourCount,
              min(created_at) FILTER (WHERE device_id = @deviceId AND created_at > @hourAgo) AS deviceHourOldest
            FROM identity.otp_challenges
            WHERE created_at > @dayAgo
              AND (phone_e164 = @phone OR ip_hash = @ipHash OR device_id = @deviceId)
            """, new
        {
            phone = subjects.Phone,
            ipHash = subjects.IpHash,
            deviceId = subjects.DeviceId,
            hourAgo = now - Hour,
            dayAgo = now - Day
        }, transaction, cancellationToken: ct));

        return new[]
        {
            Wait(windows.PhoneHourCount, options.ChallengesPerPhonePerHour, windows.PhoneHourOldest, Hour, now),
            Wait(windows.PhoneDayCount, options.ChallengesPerPhonePerDay, windows.PhoneDayOldest, Day, now),
            Wait(windows.IpHourCount, options.ChallengesPerIpPerHour, windows.IpHourOldest, Hour, now),
            Wait(windows.DeviceHourCount, options.ChallengesPerDevicePerHour, windows.DeviceHourOldest, Hour, now)
        }.Max();
    }

    private static int Wait(long count, int limit, DateTime? oldestUtc, TimeSpan window, DateTimeOffset now) =>
        count < limit
            ? 0
            : (int)Math.Ceiling((new DateTimeOffset(oldestUtc!.Value, TimeSpan.Zero) + window - now).TotalSeconds);

    private sealed record LimitWindows(
        long PhoneHourCount, DateTime? PhoneHourOldest, long PhoneDayCount, DateTime? PhoneDayOldest,
        long IpHourCount, DateTime? IpHourOldest, long DeviceHourCount, DateTime? DeviceHourOldest);
}
