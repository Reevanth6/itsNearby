using System.Threading.RateLimiting;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Security review ST-050 S-3: at most 30 duplicate checks per user an hour and 100 a day, so the check can't list
/// the city's businesses. Counted in each API replica, like the other limiters; the daily cap bounds what several
/// replicas let through. A user's windows are dropped once idle, so memory follows the users active that day.
/// </summary>
public sealed class DuplicateCheckLimiter : IDisposable
{
    public const int ChecksPerHour = 30;
    public const int ChecksPerDay = 100;

    // The chained limiter doesn't own the two it chains, so each is kept here and disposed with it.
    private readonly PartitionedRateLimiter<Guid> _hourly = PerUser(ChecksPerHour, TimeSpan.FromHours(1));
    private readonly PartitionedRateLimiter<Guid> _daily = PerUser(ChecksPerDay, TimeSpan.FromDays(1));
    private readonly PartitionedRateLimiter<Guid> _limiter;

    public DuplicateCheckLimiter() => _limiter = PartitionedRateLimiter.CreateChained(_hourly, _daily);

    /// <summary>A lease for one check by the user; not acquired once either window is used up.</summary>
    public RateLimitLease Acquire(Guid userId) => _limiter.AttemptAcquire(userId);

    /// <summary>Whether the user has a check left in both windows, taking none (a lease of 0 permits).</summary>
    public bool HasPermitLeft(Guid userId)
    {
        using var probe = _limiter.AttemptAcquire(userId, permitCount: 0);
        return probe.IsAcquired;
    }

    public void Dispose()
    {
        _limiter.Dispose();
        _hourly.Dispose();
        _daily.Dispose();
    }

    private static PartitionedRateLimiter<Guid> PerUser(int permits, TimeSpan window) =>
        PartitionedRateLimiter.Create<Guid, Guid>(userId => RateLimitPartition.GetFixedWindowLimiter(userId,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 }));
}
