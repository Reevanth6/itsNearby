namespace ItsNearby.Worker;

/// <summary>
/// Paces one polling loop of the worker and logs its failures, so a database outage doesn't flood the log (BUG-016,
/// ARC-09). The first failure is tried again after the normal interval; each further one doubles the wait, up to
/// <see cref="LongestWait"/>, so a loop starts its next try at most that long after the database is back. Only a new
/// error is logged with its stack trace; the same error again is one line.
/// Each loop has its own pacer and calls it from one poll at a time, so it needs no lock.
/// </summary>
internal sealed class PollPacer(ILogger logger, string workName, TimeSpan pollInterval)
{
    internal static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    private int _failuresInRow;
    private (Type Type, string Message, string CauseMessage)? _latestError;

    public void RecordSuccess()
    {
        if (_failuresInRow == 0) return;
        logger.LogInformation("{WorkName} works again after {FailuresInRow} failures in a row", workName,
            _failuresInRow);
        _failuresInRow = 0;
        _latestError = null;
    }

    public void RecordFailure(Exception exception)
    {
        _failuresInRow++;
        // The cause counts too: a wrapped error can keep its message while the reason under it changes.
        var error = (exception.GetType(), exception.Message, exception.GetBaseException().Message);
        if (error == _latestError)
            logger.LogError("{WorkName} failed with the same error, {FailuresInRow} times in a row; next try in "
                + "{WaitSeconds} s", workName, _failuresInRow, NextWait().TotalSeconds);
        else
            logger.LogError(exception, "{WorkName} failed; next try in {WaitSeconds} s", workName,
                NextWait().TotalSeconds);
        _latestError = error;
    }

    /// <summary>Returns early, without throwing, when the worker stops.</summary>
    public async Task WaitForNextPollAsync(TimeProvider timeProvider, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(NextWait(), timeProvider, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop condition ends the service.
        }
    }

    private TimeSpan NextWait()
    {
        // In seconds as a double: after a long outage the doubled value is past what a TimeSpan can hold.
        var doublings = Math.Max(_failuresInRow - 1, 0);
        return TimeSpan.FromSeconds(
            Math.Min(pollInterval.TotalSeconds * Math.Pow(2, doublings), LongestWait.TotalSeconds));
    }
}
