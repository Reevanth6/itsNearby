namespace ItsNearby.Infrastructure;

/// <summary>
/// Work that may take only so long (DEC-025 item 2). Past its limit the work is cancelled and the caller gets a
/// <see cref="TimeoutException"/> that says what took too long, so it can tell its own limit from a request the client
/// gave up on, which stays an <see cref="OperationCanceledException"/>.
/// </summary>
public static class TimeLimit
{
    /// <param name="work">What runs, to start the exception's message: "Waiting for a database connection".</param>
    /// <param name="limitMs">How long it may take, in milliseconds.</param>
    /// <param name="run">The work; it must stop when its token is cancelled.</param>
    /// <param name="ct">The caller's own cancellation.</param>
    /// <exception cref="TimeoutException">The work was cancelled at its limit.</exception>
    public static async Task<T> RunAsync<T>(string work, int limitMs, Func<CancellationToken, Task<T>> run,
        CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(limitMs);
        try
        {
            return await run(limit.Token);
        }
        catch (OperationCanceledException exception)
            when (limit.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException($"{work} took more than {limitMs} ms.", exception);
        }
    }

    /// <inheritdoc cref="RunAsync{T}"/>
    public static Task RunAsync(string work, int limitMs, Func<CancellationToken, Task> run, CancellationToken ct) =>
        RunAsync(work, limitMs, async limit =>
        {
            await run(limit);
            return true;
        }, ct);
}
