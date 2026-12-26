using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Trust;

/// <summary>Who sends a report, as far as anyone knows: two keys (<see cref="GuestKeys.ReportKeysOf"/>).</summary>
internal sealed record ReportCaller(byte[]? DeviceKey, byte[]? NetworkKey);

/// <summary>A limit that is reached, by its name in the metric, and when there is room again.</summary>
internal sealed record ReportLimitHit(string Limit, TimeSpan Wait);

/// <summary>
/// The limits on reports (ST-071 design §4; RPT-01.1), counted from <c>trust.report_attempts</c>, which has a row for
/// each report taken, repeats too. The device's and the address's hold across API replicas, each under a lock of its
/// own, always in that order (CS-45, CS-46). Everyone's is counted without a lock: a few too many at one moment do no
/// harm, and nobody waits for a stranger's report.
/// </summary>
internal sealed class ReportLimits(ReportOptions options, ILogger<ReportLimits> logger)
{
    public const string Device = "device";
    public const string Network = "network";
    public const string Everyone = "everyone";
    public const string Branch = "branch";

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    /// <summary>Null when the caller may report now.</summary>
    public async Task<ReportLimitHit?> ReachedAsync(ReportScope scope, ReportCaller caller, bool isFraud,
        DateTimeOffset now, CancellationToken ct)
    {
        if (caller.DeviceKey is { } device
            && await OwnAsync(scope, Device, "device_key", device, options.PerDevicePerDay, now, ct) is { } tooMany)
            return tooMany;
        if (caller.NetworkKey is { } network
            && await OwnAsync(scope, Network, "network_key", network, options.PerNetworkPerDay, now, ct) is { } hit)
            return hit;
        var limit = isFraud ? options.EveryoneFraudsPerHour : options.EveryonePerHour;
        var wait = await WaitAsync(scope, "is_fraud = @key", isFraud, limit, Hour, now, ct);
        if (wait is null) return null;
        logger.LogWarning("Everyone's report limit is reached ({Limit} an hour; frauds: {IsFraud})", limit, isFraud);
        return new ReportLimitHit(Everyone, wait.Value);
    }

    /// <summary>
    /// Design §4: new cases a day about one branch, so that one flood doesn't bury its real reports. Counted apart for
    /// those only staff see.
    /// </summary>
    public async Task<ReportLimitHit?> BranchReachedAsync(ReportScope scope, Guid branchId, bool isStaffOnly,
        DateTimeOffset now, CancellationToken ct)
    {
        var counted = await scope.ReadAsync<DateTime?>("""
            SELECT created_at FROM trust.report_cases
            WHERE branch_id = @branchId AND created_at > @since
              AND (reason = ANY(@staffOnly)) = @isStaffOnly
            ORDER BY created_at DESC OFFSET @offset LIMIT 1
            """, new
        {
            branchId, isStaffOnly, staffOnly = ReportReasons.StaffOnly, since = now - Day,
            offset = options.NewCasesPerBranchPerDay - 1
        }, ct);
        return counted is { } oldest ? new ReportLimitHit(Branch, ReportCaseRow.Utc(oldest) + Day - now) : null;
    }

    private static async Task<ReportLimitHit?> OwnAsync(ReportScope scope, string limit, string column, byte[] key,
        int most, DateTimeOffset now, CancellationToken ct)
    {
        await scope.LockAsync($"trust.report:{limit}:{Convert.ToHexString(key)}", ct);
        return await WaitAsync(scope, $"{column} = @key", key, most, Day, now, ct) is { } wait
            ? new ReportLimitHit(limit, wait)
            : null;
    }

    /// <summary>The wait until the oldest row that fills the window leaves it; the filter is never from
    /// input.</summary>
    private static async Task<TimeSpan?> WaitAsync(ReportScope scope, string filter, object key, int most,
        TimeSpan window, DateTimeOffset now, CancellationToken ct)
    {
        var filling = await scope.ReadAsync<DateTime?>($"""
            SELECT created_at FROM trust.report_attempts WHERE {filter} AND created_at > @since
            ORDER BY created_at DESC OFFSET @offset LIMIT 1
            """, new { key, since = now - window, offset = most - 1 }, ct);
        return filling is { } oldest ? ReportCaseRow.Utc(oldest) + window - now : null;
    }
}
