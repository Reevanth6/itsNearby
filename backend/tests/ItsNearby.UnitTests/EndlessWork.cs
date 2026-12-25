namespace ItsNearby.UnitTests;

/// <summary>
/// Work that ends only when it is cancelled, for tests of time limits. If nothing cancels it, it fails after a while,
/// so a limit that has gone missing fails its test and doesn't hang the test run.
/// </summary>
internal static class EndlessWork
{
    private static readonly TimeSpan LongerThanAnyLimitUnderTest = TimeSpan.FromSeconds(20);

    public static async Task UntilCancelledAsync(CancellationToken ct)
    {
        await Task.Delay(LongerThanAnyLimitUnderTest, ct);
        throw new InvalidOperationException("Nothing cancelled the work.");
    }

    /// <summary>
    /// Goes on until the limit has passed, then returns: work that didn't stop when it was cancelled. It waits for the
    /// limit itself, never for a time that should be longer: on a busy machine the two can end in either order.
    /// </summary>
    public static async Task PastAsync(CancellationToken limit)
    {
        var passed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = limit.Register(passed.SetResult);
        await passed.Task.WaitAsync(LongerThanAnyLimitUnderTest, CancellationToken.None);
    }
}
