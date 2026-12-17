using System.Diagnostics.Metrics;
using System.Net;
using ItsNearby.Adapters.Resilience;

namespace ItsNearby.UnitTests;

/// <summary>
/// ARC-06 (ST-051 design §14): a deadline per attempt, one retry for a transient failure, a circuit breaker, and
/// <c>external_calls_total</c> by adapter and outcome.
/// </summary>
public sealed class ExternalCallTests : IDisposable
{
    private static readonly ExternalCallOptions Options = new(TimeSpan.FromMilliseconds(200), Retries: 1,
        FailuresToOpen: 3, OpenFor: TimeSpan.FromSeconds(30));

    /// <summary>No retries, so each run is one attempt and one failure towards the circuit.</summary>
    private static readonly ExternalCallOptions NoRetries = Options with { Retries = 0 };

    private readonly SettableClock clock = new();
    private readonly MeterListener listener = new();
    private readonly string adapter = $"test.{Guid.NewGuid():N}";
    private readonly List<string> outcomes = [];

    public ExternalCallTests()
    {
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == ExternalCallMetrics.MeterName
                && instrument.Name == ExternalCallMetrics.CounterName)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            var tagged = tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value);
            if ((string?)tagged["adapter"] != adapter) return;
            lock (outcomes) outcomes.Add((string)tagged["outcome"]!);
        });
        listener.Start();
    }

    public void Dispose() => listener.Dispose();

    private ExternalCall Call(ExternalCallOptions? options = null) => new(adapter, options ?? Options, clock);

    private static Func<CancellationToken, Task<string>> Failing(Exception exception, Counter attempts) => _ =>
    {
        attempts.Count++;
        return Task.FromException<string>(exception);
    };

    private sealed class Counter
    {
        public int Count { get; set; }
    }

    [Fact]
    public async Task A_success_is_returned_and_counted()
    {
        Assert.Equal("found", await Call().RunAsync(_ => Task.FromResult("found"), CancellationToken.None));

        Assert.Equal([ExternalCallOutcomes.Success], outcomes);
    }

    [Fact]
    public async Task A_transient_failure_is_tried_once_more()
    {
        var attempts = 0;

        var answer = await Call().RunAsync(_ => ++attempts == 1
            ? Task.FromException<string>(new HttpRequestException("reset"))
            : Task.FromResult("found"), CancellationToken.None);

        Assert.Equal("found", answer);
        Assert.Equal([ExternalCallOutcomes.Failure, ExternalCallOutcomes.Success], outcomes);
    }

    [Fact]
    public async Task A_failure_that_isnt_transient_is_not_retried()
    {
        var attempts = new Counter();

        var refused = Failing(new HttpRequestException("bad", null, HttpStatusCode.BadRequest), attempts);

        await Assert.ThrowsAsync<HttpRequestException>(() => Call().RunAsync(refused, CancellationToken.None));

        Assert.Equal(1, attempts.Count);
        Assert.Equal([ExternalCallOutcomes.Failure], outcomes);
    }

    [Fact]
    public async Task A_transient_failure_twice_is_thrown()
    {
        var attempts = new Counter();

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Call().RunAsync(Failing(new HttpRequestException("reset"), attempts), CancellationToken.None));

        Assert.Equal(2, attempts.Count);
    }

    [Fact]
    public async Task An_attempt_past_its_deadline_is_a_timeout()
    {
        var attempts = 0;

        var timeout = await Assert.ThrowsAsync<TimeoutException>(() => Call().RunAsync(async attemptCt =>
        {
            attempts++;
            await Task.Delay(Timeout.Infinite, attemptCt);
            return "never";
        }, CancellationToken.None));

        Assert.Equal(2, attempts);
        Assert.IsAssignableFrom<OperationCanceledException>(timeout.InnerException);
        Assert.Equal([ExternalCallOutcomes.Timeout, ExternalCallOutcomes.Timeout], outcomes);
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_neither_retried_nor_counted()
    {
        using var cancelled = new CancellationTokenSource();
        var attempts = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Call().RunAsync(async attemptCt =>
        {
            attempts++;
            await cancelled.CancelAsync();
            attemptCt.ThrowIfCancellationRequested();
            return "never";
        }, cancelled.Token));

        Assert.Equal(1, attempts);
        Assert.Empty(outcomes);
    }

    [Fact]
    public async Task The_circuit_opens_after_failures_in_a_row_and_lets_a_call_through_once_its_time_is_up()
    {
        var call = Call(NoRetries);
        var attempts = new Counter();
        var broken = Failing(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable), attempts);
        for (var failure = 0; failure < Options.FailuresToOpen; failure++)
            await Assert.ThrowsAsync<HttpRequestException>(() => call.RunAsync(broken, CancellationToken.None));

        await Assert.ThrowsAsync<ExternalCallRejectedException>(() => call.RunAsync(broken, CancellationToken.None));
        Assert.Equal(Options.FailuresToOpen, attempts.Count);
        Assert.Equal(ExternalCallOutcomes.Rejected, outcomes[^1]);

        // Half open: one more failure opens it again at once; a success closes it.
        clock.UtcNow += Options.OpenFor;
        await Assert.ThrowsAsync<HttpRequestException>(() => call.RunAsync(broken, CancellationToken.None));
        await Assert.ThrowsAsync<ExternalCallRejectedException>(() => call.RunAsync(broken, CancellationToken.None));
        clock.UtcNow += Options.OpenFor;
        Assert.Equal("found", await call.RunAsync(_ => Task.FromResult("found"), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => call.RunAsync(broken, CancellationToken.None));
        Assert.Equal("found", await call.RunAsync(_ => Task.FromResult("found"), CancellationToken.None));
    }

    [Fact]
    public async Task Failures_that_arent_transient_never_open_the_circuit()
    {
        var call = Call(NoRetries);
        var attempts = new Counter();
        var refused = Failing(new HttpRequestException("bad", null, HttpStatusCode.BadRequest), attempts);

        for (var failure = 0; failure <= Options.FailuresToOpen; failure++)
            await Assert.ThrowsAsync<HttpRequestException>(() => call.RunAsync(refused, CancellationToken.None));

        Assert.Equal(Options.FailuresToOpen + 1, attempts.Count);
        Assert.DoesNotContain(ExternalCallOutcomes.Rejected, outcomes);
        Assert.Equal("found", await call.RunAsync(_ => Task.FromResult("found"), CancellationToken.None));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public void Lost_connections_server_errors_and_429_are_transient(HttpStatusCode? status, bool isTransient)
    {
        Assert.Equal(isTransient, ExternalCall.IsTransient(new HttpRequestException("x", null, status)));
    }

    [Fact]
    public async Task A_call_measured_outside_ExternalCall_counts_success_answers_timeouts_and_failures()
    {
        // ST-082: storage, the scanner and the IP database download keep their own deadlines and retries.
        Assert.Equal(1, await ExternalCallMetrics.MeasureAsync(adapter, () => Task.FromResult(1),
            CancellationToken.None));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => ExternalCallMetrics.MeasureAsync(adapter,
            () => Task.FromException<int>(new KeyNotFoundException()), CancellationToken.None,
            isAnswer: exception => exception is KeyNotFoundException));
        await Assert.ThrowsAsync<TaskCanceledException>(() => ExternalCallMetrics.MeasureAsync(adapter,
            () => Task.FromException<int>(new TaskCanceledException()), CancellationToken.None));
        await Assert.ThrowsAsync<TimeoutException>(() => ExternalCallMetrics.MeasureAsync(adapter,
            () => Task.FromException<int>(new TimeoutException()), CancellationToken.None));
        await Assert.ThrowsAsync<IOException>(() => ExternalCallMetrics.MeasureAsync(adapter,
            () => Task.FromException<int>(new IOException()), CancellationToken.None, isAnswer: _ => false));

        Assert.Equal([ExternalCallOutcomes.Success, ExternalCallOutcomes.Success, ExternalCallOutcomes.Timeout,
            ExternalCallOutcomes.Timeout, ExternalCallOutcomes.Failure], outcomes);
    }

    [Fact]
    public async Task A_measured_call_the_caller_cancelled_is_not_counted()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => ExternalCallMetrics.MeasureAsync(adapter,
            () => Task.FromException<int>(new OperationCanceledException(cancelled.Token)), cancelled.Token));

        Assert.Empty(outcomes);
    }

    [Fact]
    public void Timeouts_are_transient_and_a_bad_body_is_not()
    {
        Assert.True(ExternalCall.IsTransient(new TaskCanceledException()));
        Assert.False(ExternalCall.IsTransient(new InvalidDataException()));
    }
}
