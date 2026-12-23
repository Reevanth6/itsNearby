using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// ADR-07's daily cap on codes sent, per channel and for all phones together, so many numbers from many addresses can't
/// spend without end (ST-094 design §4). One row a day and channel in <c>identity.otp_daily_sends</c>, shared by every
/// API replica (CS-46). It counts attempts: a crash or a lost answer can count one too many, never one too few.
/// The row is locked last and only until the commit that follows. The order everywhere: the challenge (a resend), then
/// the phone, IP and device (<see cref="OtpLimits.LockAsync"/>), then the day.
/// </summary>
public sealed class OtpDailyCap(IClock clock, OtpOptions options, OtpMetrics metrics)
{
    /// <summary>Told to wait this long, not until midnight: the cap may be raised before.</summary>
    public const int RetryAfterSeconds = 900;

    /// <summary>
    /// Counts one send in the caller's transaction; false when the day's codes are used up, and the caller must then
    /// roll back. The row keeps the cap it was counted against, which the worker's gauge reads.
    /// </summary>
    public async Task<bool> TryCountAsync(DbScope scope, string channel, CancellationToken ct)
    {
        var sends = await scope.Connection.ExecuteScalarAsync<int?>(new CommandDefinition("""
            INSERT INTO identity.otp_daily_sends AS daily (day, channel, sends, daily_cap)
            VALUES ((@now AT TIME ZONE 'Asia/Kolkata')::date, @channel, 1, @cap)
            ON CONFLICT (day, channel) DO UPDATE SET sends = daily.sends + 1, daily_cap = @cap
            WHERE daily.sends < @cap
            RETURNING sends
            """, new { now = clock.UtcNow, channel, cap = options.SendsPerDay }, scope.Transaction,
            cancellationToken: ct));
        if (sends is not null) return true;
        metrics.RecordCapRefusal(channel);
        return false;
    }
}
