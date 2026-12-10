namespace ItsNearby.IntegrationTests;

/// <summary>
/// Records how long the code under test asks to wait, and lets each wait end at once. The last wait it records never
/// ends by itself, so a loop stops there until it is cancelled.
/// </summary>
internal sealed class RecordingTimeProvider(int waitsToRecord) : TimeProvider
{
    private readonly List<double> _waitSeconds = [];
    private readonly TaskCompletionSource<IReadOnlyList<double>> _allRecorded =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The waits, in order, once there are as many as asked for.</summary>
    public Task<IReadOnlyList<double>> WaitForAllAsync() => _allRecorded.Task.WaitAsync(TimeSpan.FromSeconds(30));

    /// <summary>Called by Task.Delay, by one loop at a time.</summary>
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        _waitSeconds.Add(dueTime.TotalSeconds);
        if (_waitSeconds.Count < waitsToRecord) ThreadPool.QueueUserWorkItem(_ => callback(state));
        else _allRecorded.TrySetResult(_waitSeconds);
        return new EndedTimer();
    }

    private sealed class EndedTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => false;

        public void Dispose() { }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
