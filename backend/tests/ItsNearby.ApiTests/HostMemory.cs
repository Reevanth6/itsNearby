namespace ItsNearby.ApiTests;

/// <summary>
/// For tests that a disposed test host leaves memory (BUG-018). Linked into ItsNearby.IntegrationTests.
/// </summary>
internal static class HostMemory
{
    private const int MaxRounds = 20;
    private static readonly TimeSpan PauseBetweenRounds = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Collects memory until none of the objects is left, for a bounded number of rounds. A host's last holders let
    /// go a moment after it stops (a file watch being cancelled, a logging thread ending), so one round isn't always
    /// enough; a host that something still holds is there after every round.
    /// </summary>
    public static async Task CollectAsync(IReadOnlyCollection<WeakReference> references)
    {
        for (var round = 0; round < MaxRounds; round++)
        {
            // CS-42 keeps forced collections out of code, but only a collection proves a host was released.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!references.Any(reference => reference.IsAlive))
                return;
            await Task.Delay(PauseBetweenRounds);
        }
    }
}
