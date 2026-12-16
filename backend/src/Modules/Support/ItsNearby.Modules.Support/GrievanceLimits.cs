using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Support;

/// <summary>Who raised a grievance: a signed-in user, or a guest's device and IP keys (<see cref="GuestKeys"/>).
/// </summary>
internal sealed record GrievanceCaller(Guid? UserId, byte[]? DeviceKey, byte[]? IpKey)
{
    public bool IsGuest => UserId is null;
}

/// <summary>
/// The daily grievance limits (ST-080 design §10, security S-1), counted from <c>support.grievances</c> rows so they
/// hold across API replicas: 3 a day per guest device and per guest IP, 10 per account, and a cap on all guests an
/// hour. Each key's transaction advisory lock is taken before counting and held until commit, so two requests at the
/// limit take turns and the second sees the first's row (CS-46, CS-47). Locks are taken in one order: user, device,
/// IP, the guest total. So two requests never wait on each other in a cycle (CS-45).
/// </summary>
internal sealed class GrievanceLimits(IClock clock, GrievanceOptions options, ILogger<GrievanceLimits> logger)
{
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    // One lock for all guests: guest intake runs one at a time across replicas. Fine at 200 an hour; don't reuse this
    // pattern on a busy path.
    private const string GuestTotalLock = "support.grievance:guest-total";

    /// <summary>How long until the caller may raise another grievance, or null when they may now.</summary>
    public async Task<TimeSpan?> WaitBeforeNextAsync(SupportScope scope, GrievanceCaller caller, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var windows = WindowsOf(caller);
        foreach (var window in windows)
            await LockAsync(scope, window.LockKey, ct);
        TimeSpan? longestWait = null;
        foreach (var window in windows)
        {
            var wait = await WaitForAsync(scope, window, now, ct);
            if (wait is null) continue;
            if (window.Column is null) logger.LogWarning("Guest grievance cap reached ({Limit} an hour)", window.Limit);
            longestWait = longestWait is { } longest && longest > wait ? longest : wait;
        }
        return longestWait;
    }

    private List<LimitWindow> WindowsOf(GrievanceCaller caller)
    {
        if (caller.UserId is { } userId)
            return [new($"support.grievance:user:{userId}", "user_id", userId, options.PerUserPerDay, Day)];
        var windows = new List<LimitWindow>();
        if (caller.DeviceKey is { } deviceKey)
            windows.Add(new(LockKeyOf("device", deviceKey), "device_key", deviceKey, options.GuestPerDevicePerDay,
                Day));
        if (caller.IpKey is { } ipKey)
            windows.Add(new(LockKeyOf("ip", ipKey), "ip_key", ipKey, options.GuestPerIpPerDay, Day));
        windows.Add(new(GuestTotalLock, null, null, options.GuestPerHourTotal, Hour));
        return windows;
    }

    private static string LockKeyOf(string kind, byte[] key) => $"support.grievance:{kind}:{Convert.ToHexString(key)}";

    private static Task LockAsync(SupportScope scope, string lockKey, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(hashtextextended(@lockKey, 0))", new { lockKey }, scope.Transaction,
            cancellationToken: ct));

    /// <summary>The wait until the oldest row in the window leaves it, when the window is full.</summary>
    private static async Task<TimeSpan?> WaitForAsync(SupportScope scope, LimitWindow window, DateTimeOffset now,
        CancellationToken ct)
    {
        // The column name comes from WindowsOf, never from input. A guest row is one with a guest key: a closed
        // account's rows also lose their user, but never had keys. Keys go after a day, past this hourly window.
        var filter = window.Column is null
            ? "(device_key IS NOT NULL OR ip_key IS NOT NULL)"
            : $"{window.Column} = @key";
        var sql = $"""
            SELECT created_at FROM support.grievances
            WHERE {filter} AND created_at > @since
            ORDER BY created_at DESC OFFSET @offset LIMIT 1
            """;
        var oldestCounted = await scope.Connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(
            sql, new { key = window.Key, since = now - window.Length, offset = window.Limit - 1 }, scope.Transaction,
            cancellationToken: ct));
        // Npgsql reads timestamptz as a UTC DateTime.
        return oldestCounted is { } oldest ? new DateTimeOffset(oldest, TimeSpan.Zero) + window.Length - now : null;
    }

    private sealed record LimitWindow(string LockKey, string? Column, object? Key, int Limit, TimeSpan Length);
}

/// <summary>A connection and its transaction, passed together.</summary>
internal sealed record SupportScope(NpgsqlConnection Connection, NpgsqlTransaction Transaction);
