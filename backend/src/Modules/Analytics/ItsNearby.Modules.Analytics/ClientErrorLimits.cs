using System.Threading.RateLimiting;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// "Analytics:ClientErrors" (ST-088 design §4; security review S-1, S-2). All PROVISIONAL, for each API replica.
/// </summary>
public sealed class ClientErrorOptions
{
    public int PerAddressPerMinute { get; set; } = 10;

    public int PerAddressPerHour { get; set; } = 60;

    /// <summary>From all addresses together: with IPv6 one sender can have thousands (S-2).</summary>
    public int TotalPerMinute { get; set; } = 300;

    /// <summary>Log lines for one fault in an hour; the counter keeps counting.</summary>
    public int LinesPerErrorPerHour { get; set; } = 5;

    /// <summary>Of which one address gets this many, so one sender can't use up a real fault's lines.</summary>
    public int LinesPerErrorPerAddressPerHour { get; set; } = 2;

    /// <summary>Different faults logged in an hour, for each platform.</summary>
    public int DistinctPerHour { get; set; } = 200;

    /// <summary>Of which one address may bring this many, so a few can't use up everyone's room (S-1).</summary>
    public int DistinctPerAddressPerHour { get; set; } = 10;

    /// <summary>
    /// Kept beyond <see cref="DistinctPerHour"/> for faults that differ in what the lists hold (page, kind, name,
    /// problem), not only in what the sender can make up.
    /// </summary>
    public int ReservedPerHour { get; set; } = 50;

    public void EnsureValid()
    {
        int[] values =
        [
            PerAddressPerMinute, PerAddressPerHour, TotalPerMinute, LinesPerErrorPerHour,
            LinesPerErrorPerAddressPerHour, DistinctPerHour, DistinctPerAddressPerHour, ReservedPerHour
        ];
        if (values.Any(value => value <= 0))
            throw new InvalidOperationException("Every Analytics:ClientErrors setting must be greater than 0.");
        if (DistinctPerAddressPerHour >= DistinctPerHour)
            throw new InvalidOperationException(
                "Analytics:ClientErrors:DistinctPerAddressPerHour must be less than DistinctPerHour.");
    }
}

/// <summary>
/// Reports an address may send. Its own allowance, not the guests' (03 §4.3): a page that fails must not also use up
/// the visitor's searches. Phones behind one carrier address share it, so what is lost is a report, never a page.
/// </summary>
public sealed class ClientErrorLimiter(AnalyticsOptions options) : IDisposable
{
    /// <summary>
    /// Addresses are counted in this many groups, so the memory is bounded however many there are; two that fall in one
    /// share its allowance.
    /// </summary>
    private const int AddressGroups = 4096;

    private readonly FixedWindowRateLimiter _total = new(new FixedWindowRateLimiterOptions
    {
        PermitLimit = options.ClientErrors.TotalPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
    });

    private readonly PartitionedRateLimiter<int> _limiter = PartitionedRateLimiter.CreateChained(
        Windows(options.ClientErrors.PerAddressPerMinute, TimeSpan.FromMinutes(1)),
        Windows(options.ClientErrors.PerAddressPerHour, TimeSpan.FromHours(1)));

    /// <summary>
    /// The address's own first: what it refuses must not use up the total, or one sender would stop everyone's reports
    /// (architect hook on d46c02a2). When the total refuses, the address's permit is spent all the same: in a flood an
    /// honest one loses some reports, never a page.
    /// </summary>
    public bool TryAcquire(string address)
    {
        // The hash is seeded for each process, so nobody can choose to share another's group.
        using var own = _limiter.AttemptAcquire((int)((uint)address.GetHashCode() % AddressGroups));
        if (!own.IsAcquired) return false;
        using var total = _total.AttemptAcquire();
        return total.IsAcquired;
    }

    public void Dispose()
    {
        _total.Dispose();
        _limiter.Dispose();
    }

    private static PartitionedRateLimiter<int> Windows(int permits, TimeSpan window) =>
        PartitionedRateLimiter.Create<int, int>(group => RateLimitPartition.GetFixedWindowLimiter(group,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 }));
}

/// <summary>A fault as the quota tells it from others: who sent it, what the lists say of it, and all of it.</summary>
public sealed record ReportedFault(string Address, string Listed, string Whole);

/// <summary>A log quota for each platform, so a flood on one can't hide the other's faults (design §9.4).</summary>
public sealed class ClientErrorLogQuotas(AnalyticsOptions options, IClock clock)
{
    public ClientErrorLogQuota Web { get; } = new(options, clock);

    public ClientErrorLogQuota Android { get; } = new(options, clock);
}

/// <summary>
/// Which reports become a log line: the first few of each fault in the hour, so a flood of one can't hide another. How
/// many different ones is bounded, for each address and in all, so the memory is too, and when that room is used up a
/// fault whose page and kind are new still gets one. Counted for each clock hour.
/// </summary>
public sealed class ClientErrorLogQuota(AnalyticsOptions options, IClock clock)
{
    private readonly ClientErrorOptions _limits = options.ClientErrors;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _lines = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Whole, string Address), int> _linesByAddress = [];
    private readonly Dictionary<string, int> _newByAddress = new(StringComparer.Ordinal);
    private readonly HashSet<string> _listed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _refusals = new(StringComparer.Ordinal);
    private int _reserved;
    private long _hour;

    /// <summary>Takes a line for this fault, or false when it has had its share or there is no room.</summary>
    public bool TryTake(ReportedFault fault)
    {
        lock (_gate)
        {
            StartHour();
            if (_lines.TryGetValue(fault.Whole, out var lines))
            {
                var own = _linesByAddress.GetValueOrDefault((fault.Whole, fault.Address));
                if (lines >= _limits.LinesPerErrorPerHour || own >= _limits.LinesPerErrorPerAddressPerHour)
                    return false;
                _lines[fault.Whole] = lines + 1;
                _linesByAddress[(fault.Whole, fault.Address)] = own + 1;
                return true;
            }
            var brought = _newByAddress.GetValueOrDefault(fault.Address);
            if (brought >= _limits.DistinctPerAddressPerHour || !HasRoomFor(fault)) return false;
            _newByAddress[fault.Address] = brought + 1;
            _listed.Add(fault.Listed);
            _lines[fault.Whole] = 1;
            _linesByAddress[(fault.Whole, fault.Address)] = 1;
            return true;
        }
    }

    /// <summary>
    /// Takes a line for a refused report, by the name of the field: a few an hour, or refusals would be the flood.
    /// </summary>
    public bool TryTakeRefusal(string field)
    {
        lock (_gate)
        {
            StartHour();
            var lines = _refusals.GetValueOrDefault(field);
            if (lines >= _limits.LinesPerErrorPerHour) return false;
            _refusals[field] = lines + 1;
            return true;
        }
    }

    private bool HasRoomFor(ReportedFault fault)
    {
        if (_lines.Count < _limits.DistinctPerHour) return true;
        if (_listed.Contains(fault.Listed) || _reserved >= _limits.ReservedPerHour) return false;
        _reserved++;
        return true;
    }

    private void StartHour()
    {
        var hour = clock.UtcNow.ToUnixTimeSeconds() / 3600;
        if (hour == _hour) return;
        _hour = hour;
        _lines.Clear();
        _linesByAddress.Clear();
        _newByAddress.Clear();
        _listed.Clear();
        _refusals.Clear();
        _reserved = 0;
    }
}
