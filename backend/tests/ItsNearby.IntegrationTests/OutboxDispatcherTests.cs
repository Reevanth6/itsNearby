using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class OutboxDispatcherTests(PostgresFixture database)
{
    [Fact]
    public async Task Published_event_reaches_its_handler_once_and_is_marked_published()
    {
        // ARC-04.3, ARC-04.4
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType);
        var eventId = await WriteEventAsync(eventType);
        var dispatcher = CreateDispatcher(handler);

        await RunOneCycleAsync(dispatcher, handler);

        Assert.Equal([eventId], handler.ReceivedEventIds);
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Handler_is_not_called_again_for_an_event_it_already_consumed()
    {
        // ARC-04.4: inbox_consumptions dedupe makes redelivery safe.
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType);
        var eventId = await WriteEventAsync(eventType);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            await connection.ExecuteAsync(
                "INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@consumer, @eventId)",
                new { consumer = handler.ConsumerName, eventId });
        }

        await RunOneCycleAsync(CreateDispatcher(handler), handler);

        Assert.Empty(handler.ReceivedEventIds);
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Event_without_handlers_is_still_marked_published()
    {
        var eventId = await WriteEventAsync(UniqueEventType());

        await RunOneCycleAsync(CreateDispatcher(), handlers: []);

        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Handler_that_failed_is_called_again_on_the_next_due_cycle()
    {
        // ARC-04.4/04.5 regression (architect review, ST-001): a failed delivery must not be recorded as consumed,
        // otherwise the retry skips the handler and the event is silently dropped.
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType, failuresBeforeSuccess: 1);
        var eventId = await WriteEventAsync(eventType);
        var dispatcher = CreateDispatcher(handler);

        await RunOneCycleAsync(dispatcher, handler);
        Assert.Null(await ReadPublishedAtAsync(eventId));
        await MakeDueNowAsync(eventId);
        await RunOneCycleAsync(dispatcher, handler);

        Assert.Equal(2, handler.CallCount);
        Assert.Equal([eventId], handler.ReceivedEventIds);
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Handler_that_succeeded_is_not_called_again_when_another_handler_fails()
    {
        // Successful consumers keep their inbox row; only the failed consumer is retried (ARC-04.4).
        var eventType = UniqueEventType();
        var succeedingHandler = new RecordingHandler(eventType, consumerSuffix: "ok");
        var failingHandler = new RecordingHandler(eventType, consumerSuffix: "flaky", failuresBeforeSuccess: 1);
        var eventId = await WriteEventAsync(eventType);
        var dispatcher = CreateDispatcher(succeedingHandler, failingHandler);

        await RunOneCycleAsync(dispatcher, succeedingHandler, failingHandler);
        await MakeDueNowAsync(eventId);
        await RunOneCycleAsync(dispatcher, succeedingHandler, failingHandler);

        Assert.Equal(1, succeedingHandler.CallCount);
        Assert.Equal(2, failingHandler.CallCount);
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Failed_event_is_retried_later_with_backoff()
    {
        // ARC-04.5: min(2^attempts × 5 s, 30 min) plus jitter.
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType, failWith: "handler exploded");
        var eventId = await WriteEventAsync(eventType);

        await RunOneCycleAsync(CreateDispatcher(handler), handler);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var row = await connection.QuerySingleAsync<(short Attempts, string LastError, bool IsDelayed, bool IsPublished)>(
            "SELECT attempts, last_error, available_at > now() + interval '9 seconds', published_at IS NOT NULL " +
            "FROM platform.outbox_events WHERE id = @eventId", new { eventId });
        Assert.Equal(1, row.Attempts);
        Assert.Equal("handler exploded", row.LastError);
        Assert.True(row.IsDelayed);
        Assert.False(row.IsPublished);

        await MakeDueNowAsync(eventId);
        await RunOneCycleAsync(CreateDispatcher(handler), handler);

        Assert.Equal(2, handler.CallCount);
        var attemptsAfterRetry = await connection.ExecuteScalarAsync<short>(
            "SELECT attempts FROM platform.outbox_events WHERE id = @eventId", new { eventId });
        Assert.Equal(2, attemptsAfterRetry);
    }

    [Fact]
    public async Task Event_goes_to_dead_letters_after_the_tenth_failed_attempt()
    {
        // ARC-04.5
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType, failWith: "still broken");
        var eventId = await WriteEventAsync(eventType, previousAttempts: 9);

        await RunOneCycleAsync(CreateDispatcher(handler), handler);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var deadLetterError = await connection.ExecuteScalarAsync<string>(
            "SELECT error FROM platform.dead_letters WHERE source = 'OUTBOX' AND source_id = @eventId", new { eventId });
        Assert.Equal("still broken", deadLetterError);
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Handler_timeout_is_recorded_as_a_failed_attempt_not_a_shutdown()
    {
        // Architect review (ST-001): an HttpClient timeout surfaces as TaskCanceledException. Without a shutdown
        // it must go through backoff, not roll back the whole batch and become a poison event.
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType, throwCancellation: true);
        var eventId = await WriteEventAsync(eventType);

        await RunOneCycleAsync(CreateDispatcher(handler), handler);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var attempts = await connection.ExecuteScalarAsync<short>(
            "SELECT attempts FROM platform.outbox_events WHERE id = @eventId", new { eventId });
        Assert.Equal(1, attempts);
        Assert.Null(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Shutdown_during_a_handler_rolls_back_and_leaves_the_event_pending()
    {
        var eventType = UniqueEventType();
        using var stopping = new CancellationTokenSource();
        var handler = new RecordingHandler(eventType, throwCancellation: true, onHandle: () => stopping.Cancel());
        var eventId = await WriteEventAsync(eventType);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateDispatcher(handler).DispatchBatchAsync(new IIntegrationEventHandler[] { handler }.ToLookup(h => h.EventType), stopping.Token));

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var attempts = await connection.ExecuteScalarAsync<short>(
            "SELECT attempts FROM platform.outbox_events WHERE id = @eventId", new { eventId });
        Assert.Equal(0, attempts);
        Assert.Null(await ReadPublishedAtAsync(eventId));
        await MarkPublishedAsync(eventId);   // keep later tests' cycles clean
    }

    [Fact]
    public async Task Safe_cycle_swallows_cancellation_during_shutdown()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exception = await Record.ExceptionAsync(() =>
            CreateDispatcher().DispatchSafelyAsync(Array.Empty<IIntegrationEventHandler>().ToLookup(h => h.EventType), cancelled.Token));

        Assert.Null(exception);
    }

    [Fact]
    public async Task Background_service_dispatches_until_stopped()
    {
        var eventType = UniqueEventType();
        var handler = new RecordingHandler(eventType);
        var eventId = await WriteEventAsync(eventType);
        var dispatcher = CreateDispatcher(handler);

        await dispatcher.StartAsync(CancellationToken.None);
        await handler.WaitForFirstEventAsync(TimeSpan.FromSeconds(20));
        // Wait for the cycle to commit, not just for the handler call, so a full cycle completes before stopping.
        var publishedAt = await WaitUntilPublishedAsync(eventId, TimeSpan.FromSeconds(20));
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.Contains(eventId, handler.ReceivedEventIds);
        Assert.NotNull(publishedAt);
        Assert.True(dispatcher.ExecuteTask!.IsCompletedSuccessfully);
    }

    private async Task<DateTime?> WaitUntilPublishedAsync(Guid eventId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        DateTime? publishedAt;
        while ((publishedAt = await ReadPublishedAtAsync(eventId)) is null && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        return publishedAt;
    }

    [Fact]
    public async Task Background_service_keeps_running_after_failing_cycles()
    {
        // A database outage must not crash the worker; the next cycle retries.
        await using var unreachableDataSource = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");
        var logger = new ErrorCountingLogger(errorsToWaitFor: 2);
        var dispatcher = new OutboxDispatcher(unreachableDataSource, [], logger);

        await dispatcher.StartAsync(CancellationToken.None);
        await logger.WaitAsync(TimeSpan.FromSeconds(30));
        var isRunningAfterFailures = dispatcher.ExecuteTask is { IsCompleted: false };
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.True(isRunningAfterFailures);
        Assert.True(dispatcher.ExecuteTask!.IsCompletedSuccessfully);
    }

    private OutboxDispatcher CreateDispatcher(params IIntegrationEventHandler[] handlers) =>
        new(database.DataSource, handlers, NullLogger<OutboxDispatcher>.Instance);

    private static Task RunOneCycleAsync(OutboxDispatcher dispatcher, params IIntegrationEventHandler[] handlers) =>
        dispatcher.DispatchBatchAsync(handlers.ToLookup(handler => handler.EventType), CancellationToken.None);

    private async Task<Guid> WriteEventAsync(string eventType, short previousAttempts = 0)
    {
        var aggregateId = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new OutboxWriter(new UuidV7Generator()).WriteAsync(connection, transaction, eventType, "Test",
            aggregateId, new { aggregateId }, Guid.CreateVersion7());
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "UPDATE platform.outbox_events SET attempts = @previousAttempts WHERE aggregate_id = @aggregateId RETURNING id",
            new { previousAttempts, aggregateId }, transaction);
        await transaction.CommitAsync();
        return eventId;
    }

    private async Task MarkPublishedAsync(Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE platform.outbox_events SET published_at = now() WHERE id = @eventId", new { eventId });
    }

    // Skips the backoff wait so the next cycle picks the event up immediately.
    private async Task MakeDueNowAsync(Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE platform.outbox_events SET available_at = now() WHERE id = @eventId", new { eventId });
    }

    private async Task<DateTime?> ReadPublishedAtAsync(Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<DateTime?>(
            "SELECT published_at FROM platform.outbox_events WHERE id = @eventId", new { eventId });
    }

    // Unique per test so parallel tests never see each other's events.
    private static string UniqueEventType() => $"Test.{Guid.CreateVersion7():N}";

    /// <summary>
    /// Test handler. It can fail forever (<paramref name="failWith"/>), fail a set number of times before
    /// succeeding, or throw a cancellation, like an HttpClient timeout.
    /// </summary>
    private sealed class RecordingHandler(
        string eventType,
        string? failWith = null,
        int failuresBeforeSuccess = 0,
        bool throwCancellation = false,
        Action? onHandle = null,
        string consumerSuffix = "") : IIntegrationEventHandler
    {
        private readonly TaskCompletionSource _firstEventReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remainingFailures = failuresBeforeSuccess;

        public List<Guid> ReceivedEventIds { get; } = [];
        public int CallCount { get; private set; }
        public string ConsumerName => $"recorder-{eventType}{consumerSuffix}";
        public string EventType => eventType;

        public Task HandleAsync(IntegrationEvent evt, CancellationToken ct)
        {
            CallCount++;
            onHandle?.Invoke();
            if (throwCancellation)
                throw new TaskCanceledException("simulated timeout or shutdown");
            if (failWith is not null)
                throw new InvalidOperationException(failWith);
            if (_remainingFailures > 0)
            {
                _remainingFailures--;
                throw new InvalidOperationException("transient failure");
            }

            ReceivedEventIds.Add(evt.Id);
            _firstEventReceived.TrySetResult();
            return Task.CompletedTask;
        }

        public Task WaitForFirstEventAsync(TimeSpan timeout) => _firstEventReceived.Task.WaitAsync(timeout);
    }

    /// <summary>Signals once the dispatcher has logged the given number of errors (failed cycles).</summary>
    private sealed class ErrorCountingLogger(int errorsToWaitFor) : ILogger<OutboxDispatcher>
    {
        private readonly TaskCompletionSource _enoughErrors = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _errorCount;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && Interlocked.Increment(ref _errorCount) >= errorsToWaitFor)
                _enoughErrors.TrySetResult();
        }

        public Task WaitAsync(TimeSpan timeout) => _enoughErrors.Task.WaitAsync(timeout);
    }
}
