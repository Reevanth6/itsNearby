using ItsNearby.Infrastructure;

namespace ItsNearby.UnitTests;

/// <summary>
/// Work that may take only so long (DEC-025 item 2): what its caller gets in time, past the limit, and when something
/// else ends it.
/// </summary>
public sealed class TimeLimitTests
{
    private const int ShortMs = 20;
    private const int UnhurriedMs = 10_000;

    [Fact]
    public async Task Work_done_in_time_returns_its_result()
    {
        Assert.Equal(7, await TimeLimit.RunAsync("Counting", UnhurriedMs, _ => Task.FromResult(7), default));
    }

    [Fact]
    public async Task Work_past_its_limit_is_cancelled_and_the_caller_hears_what_took_too_long()
    {
        var failure = await Assert.ThrowsAsync<TimeoutException>(
            () => TimeLimit.RunAsync("Writing", ShortMs, EndlessWork.UntilCancelledAsync, default));

        Assert.Equal("Writing took more than 20 ms.", failure.Message);
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_a_timeout()
    {
        using var callerCancels = new CancellationTokenSource(ShortMs);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TimeLimit.RunAsync("Writing", UnhurriedMs,
            EndlessWork.UntilCancelledAsync, callerCancels.Token));
    }

    [Fact]
    public async Task What_ends_the_work_before_its_limit_is_passed_on()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => TimeLimit.RunAsync("Writing", UnhurriedMs,
            _ => Task.FromException(new InvalidOperationException("It failed.")), default));
        await Assert.ThrowsAsync<OperationCanceledException>(() => TimeLimit.RunAsync("Writing", UnhurriedMs,
            _ => Task.FromException(new OperationCanceledException("It gave up by itself.")), default));
    }
}
