using ItsNearby.Infrastructure;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// Connections that were never opened, for code that only passes them on. Getting one can be made to fail, to take some
/// time, or to hang until it is cancelled, as it does while every connection of the pool is taken.
/// </summary>
internal sealed class FakeConnections : IDbConnectionFactory
{
    private int openCount;
    private bool isHanging;

    public int OpenCount => openCount;

    public Exception? Failure { get; set; }

    public TimeSpan Wait { get; set; } = TimeSpan.Zero;

    /// <summary>The connection handed out last.</summary>
    public NpgsqlConnection? Latest { get; private set; }

    public void Hang() => isHanging = true;

    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref openCount);
        if (isHanging) await EndlessWork.UntilCancelledAsync(ct);
        await Task.Delay(Wait, ct);
        if (Failure is not null) throw Failure;
        return Latest = new NpgsqlConnection();
    }
}
