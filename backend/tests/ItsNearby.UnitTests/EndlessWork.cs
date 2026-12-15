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
}
