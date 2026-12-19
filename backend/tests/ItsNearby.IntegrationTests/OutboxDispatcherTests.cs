using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ARC-04.3..04.5 (ST-030): the dispatcher queues one delivery job per consumer and event, and the job runner
/// delivers it through the inbox. Each test uses its own event type and consumers, and a runner leases only the job
/// types it has handlers for, so tests never see each other's work. Each test starts with no pending event: a
/// dispatch takes the 100 oldest, and the events other test classes leave pending (every API test that writes an
/// outbox event) would otherwise fill the batch before this test's own event.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OutboxDispatcherTests(PostgresFixture database) : IAsyncLifetime
{
    private const string OtherQueue = "test-other";
    private readonly TestClock _clock = new();

    /// <summary>
    /// The collection runs one test at a time, so no other test's event is pending for its own dispatch here. That
    /// holds only while every class on the database is in it, which <see cref="PostgresCollectionTests"/> checks.
    /// </summary>
    public Task InitializeAsync() =>
        ExecuteAsync("UPDATE platform.outbox_events SET published_at = now() WHERE published_at IS NULL", new { });

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task An_event_gets_one_delivery_job_per_consumer_on_its_queue_and_is_marked_published()
    {
        // ARC-04.5: per-consumer fan-out to platform.jobs; ARC-04.7: each consumer's own queue.
        var eventType = UniqueEventType();
        var indexer = new RecordingConsumer(eventType, "indexer", queue: OtherQueue);
        var notifier = new RecordingConsumer(eventType, "notifier");
        var eventId = await WriteEventAsync(eventType);

        await CreateDispatcher(indexer, notifier).DispatchBatchAsync(CancellationToken.None);

        var jobs = await ReadDeliveryJobsAsync(eventId);
        Assert.Equal(
            [
                (EventDeliveries.JobTypeFor(indexer), OtherQueue),
                (EventDeliveries.JobTypeFor(notifier), Jobs.DefaultQueue)
            ],
            jobs.Select(job => (job.Type, job.Queue)).Order());
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task An_event_nobody_consumes_is_marked_published_without_a_job()
    {
        var eventId = await WriteEventAsync(UniqueEventType());

        await CreateDispatcher().DispatchBatchAsync(CancellationToken.None);

        Assert.Empty(await ReadDeliveryJobsAsync(eventId));
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task A_consumer_receives_the_whole_envelope_once_and_its_writes_commit_with_its_inbox_row()
    {
        // ARC-04.2, ARC-04.4: the consumer's writes, its inbox row and the job's success commit together.
        var eventType = UniqueEventType();
        var consumer = new RecordingConsumer(eventType, "indexer", writeMarker: true);
        var eventId = await WriteEventAsync(eventType);
        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);

        await DrainAsync(consumer);
        await DrainAsync(consumer);

        var delivered = Assert.Single(consumer.Received);
        Assert.Equal((eventId, eventType, 1, "Test"),
            (delivered.Id, delivered.Type, delivered.Version, delivered.AggregateType));
        Assert.Contains(delivered.AggregateId.ToString(), delivered.PayloadJson);
        Assert.True(await IsConsumedAsync(consumer, eventId));
        Assert.True(await HasMarkerAsync(consumer, eventId));
    }

    [Fact]
    public async Task A_failing_consumer_is_retried_alone_and_its_writes_and_inbox_row_roll_back()
    {
        // ARC-04.5: a failing consumer doesn't block, or repeat, another consumer of the same event.
        var eventType = UniqueEventType();
        var steady = new RecordingConsumer(eventType, "steady");
        var flaky = new RecordingConsumer(eventType, "flaky", writeMarker: true, failuresBeforeSuccess: 1);
        var eventId = await WriteEventAsync(eventType);
        await CreateDispatcher(steady, flaky).DispatchBatchAsync(CancellationToken.None);

        await DrainAsync(steady, flaky);

        Assert.Equal((1, 1), (steady.CallCount, flaky.CallCount));
        Assert.False(await IsConsumedAsync(flaky, eventId));
        Assert.False(await HasMarkerAsync(flaky, eventId));
        var retry = Assert.Single(await ReadDeliveryJobsAsync(eventId), job => job.Status == "QUEUED");
        Assert.Equal(EventDeliveries.JobTypeFor(flaky), retry.Type);

        _clock.Advance(TimeSpan.FromHours(1));
        await DrainAsync(steady, flaky);

        Assert.Equal((1, 2), (steady.CallCount, flaky.CallCount));
        Assert.True(await HasMarkerAsync(flaky, eventId));
    }

    [Fact]
    public async Task A_delivery_already_in_the_inbox_is_not_given_to_the_consumer_again()
    {
        // ARC-04.4, ARC-04.9: a replayed or repeated delivery is safe.
        var eventType = UniqueEventType();
        var consumer = new RecordingConsumer(eventType, "indexer");
        var eventId = await WriteEventAsync(eventType);
        await ExecuteAsync("INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@consumer, @eventId)",
            new { consumer = consumer.ConsumerName, eventId });
        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);

        await DrainAsync(consumer);

        Assert.Equal(0, consumer.CallCount);
        Assert.Equal("SUCCEEDED", Assert.Single(await ReadDeliveryJobsAsync(eventId)).Status);
    }

    [Fact]
    public async Task A_delivery_for_an_event_no_longer_stored_fails_and_is_retried()
    {
        var consumer = new RecordingConsumer(UniqueEventType(), "indexer");
        var missingEventId = Guid.CreateVersion7();
        await EnqueueAsync(EventDeliveries.NewJobFor(consumer, missingEventId, Guid.CreateVersion7(), null));

        await DrainAsync(consumer);

        var job = Assert.Single(await ReadDeliveryJobsAsync(missingEventId));
        Assert.Equal(("QUEUED", $"Outbox event {missingEventId} is no longer stored."), (job.Status, job.LastError));
        Assert.False(await IsConsumedAsync(consumer, missingEventId));
        Assert.Equal(0, consumer.CallCount);
    }

    [Fact]
    public async Task A_second_dispatch_of_an_event_queues_no_second_job_while_the_first_is_active()
    {
        // The dedup key: an event dispatched again (an operator clearing published_at, a replay) while its first
        // delivery is still queued or running.
        var consumer = new RecordingConsumer(UniqueEventType(), "indexer");
        var eventId = Guid.CreateVersion7();

        await EnqueueAsync(EventDeliveries.NewJobFor(consumer, eventId, Guid.CreateVersion7(), null));
        await EnqueueAsync(EventDeliveries.NewJobFor(consumer, eventId, Guid.CreateVersion7(), null));

        Assert.Single(await ReadDeliveryJobsAsync(eventId));
    }

    [Fact]
    public void The_dispatcher_refuses_to_start_when_no_runner_serves_a_consumer_queue()
    {
        var consumer = new RecordingConsumer(UniqueEventType(), "indexer", queue: "search-index");

        var refusal = Assert.Throws<InvalidOperationException>(() => new OutboxDispatcher(database.DataSource,
            [consumer], Queues(Jobs.DefaultQueue), Scheduler(), NullLogger<OutboxDispatcher>.Instance));

        Assert.Equal(
            $"Event consumer '{consumer.ConsumerName}' uses queue 'search-index', which Jobs:Queues doesn't run.",
            refusal.Message);
    }

    [Fact]
    public async Task A_cycle_cancelled_after_queueing_some_jobs_rolls_them_back_and_leaves_the_event_pending()
    {
        // CS-47: the second consumer's insert waits on another transaction's uncommitted job with its dedup key;
        // shutdown cancels it after the first consumer's job was queued.
        var eventType = UniqueEventType();
        var first = new RecordingConsumer(eventType, "first");
        var second = new RecordingConsumer(eventType, "second");
        var eventId = await WriteEventAsync(eventType);
        await using var blocker = await database.DataSource.OpenConnectionAsync();
        await using var blockingTransaction = await blocker.BeginTransactionAsync();
        await Scheduler().EnqueueAsync(blocker, blockingTransaction,
            EventDeliveries.NewJobFor(second, eventId, Guid.CreateVersion7(), null), CancellationToken.None);
        using var stopping = new CancellationTokenSource();

        var cycle = CreateDispatcher(first, second).DispatchBatchAsync(stopping.Token);
        var isCycleBlocked = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, blocker.ProcessID);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cycle);
        await blockingTransaction.RollbackAsync();

        Assert.True(isCycleBlocked);

        Assert.Empty(await ReadDeliveryJobsAsync(eventId));
        Assert.Null(await ReadPublishedAtAsync(eventId));
        await MarkPublishedAsync(eventId);
    }

    [Fact]
    public async Task An_event_locked_by_another_cycle_is_left_to_it()
    {
        // ARC-04.3 across worker replicas: SKIP LOCKED.
        var eventType = UniqueEventType();
        var consumer = new RecordingConsumer(eventType, "indexer");
        var eventId = await WriteEventAsync(eventType);
        await using var otherWorker = await database.DataSource.OpenConnectionAsync();
        await using var otherCycle = await otherWorker.BeginTransactionAsync();
        await otherWorker.ExecuteAsync("SELECT id FROM platform.outbox_events WHERE id = @eventId FOR UPDATE",
            new { eventId }, otherCycle);

        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);
        var jobsWhileLocked = await ReadDeliveryJobsAsync(eventId);
        await otherCycle.RollbackAsync();
        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);

        Assert.Empty(jobsWhileLocked);
        Assert.Single(await ReadDeliveryJobsAsync(eventId));
        Assert.NotNull(await ReadPublishedAtAsync(eventId));
    }

    [Fact]
    public async Task Two_cycles_at_once_queue_each_delivery_once()
    {
        // ARC-04.3, CS-48: two worker replicas dispatching the same pending events.
        var eventType = UniqueEventType();
        var consumer = new RecordingConsumer(eventType, "indexer");
        var eventIds = new List<Guid>();
        for (var index = 0; index < 20; index++) eventIds.Add(await WriteEventAsync(eventType));

        await Task.WhenAll(CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None),
            CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None));

        foreach (var eventId in eventIds)
        {
            Assert.Single(await ReadDeliveryJobsAsync(eventId));
            Assert.NotNull(await ReadPublishedAtAsync(eventId));
        }
    }

    [Fact]
    public async Task Two_deliveries_of_one_event_to_one_consumer_at_once_run_it_once()
    {
        // ARC-04.4, CS-48: the second delivery waits on the first's inbox row, then skips.
        var eventType = UniqueEventType();
        using var firstDeliveryHeld = new SemaphoreSlim(0);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new RecordingConsumer(eventType, "indexer", onHandle: async () =>
        {
            firstDeliveryHeld.Release();
            await release.Task;
        });
        var eventId = await WriteEventAsync(eventType);
        var delivery = new EventDeliveryJob(consumer);
        await using var firstConnection = await database.DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();
        await using var secondConnection = await database.DataSource.OpenConnectionAsync();
        await using var secondTransaction = await secondConnection.BeginTransactionAsync();

        var firstDelivery = delivery.HandleAsync(Execution(delivery, eventId, firstConnection, firstTransaction),
            CancellationToken.None);
        bool isSecondWaiting;
        Task secondDelivery;
        try
        {
            Assert.True(await firstDeliveryHeld.WaitAsync(TimeSpan.FromSeconds(20)));
            secondDelivery = delivery.HandleAsync(Execution(delivery, eventId, secondConnection, secondTransaction),
                CancellationToken.None);
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource,
                firstConnection.ProcessID);
        }
        finally
        {
            release.TrySetResult();
            await firstDelivery;
            await firstTransaction.CommitAsync();
        }
        await secondDelivery;
        await secondTransaction.CommitAsync();

        Assert.True(isSecondWaiting);
        Assert.Equal(1, consumer.CallCount);
        await MarkPublishedAsync(eventId);
    }

    [Fact]
    public void The_dispatcher_refuses_to_start_with_two_consumers_of_one_name()
    {
        var eventType = UniqueEventType();

        var refusal = Assert.Throws<InvalidOperationException>(() => CreateDispatcher(
            new RecordingConsumer(eventType, "indexer"), new RecordingConsumer(eventType, "indexer")));

        Assert.Equal($"Two event consumers are named 'indexer-{eventType}'.", refusal.Message);
    }

    [Fact]
    public async Task Safe_cycle_swallows_cancellation_during_shutdown()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var exception = await Record.ExceptionAsync(() => CreateDispatcher().DispatchSafelyAsync(cancelled.Token));

        Assert.Null(exception);
    }

    [Fact]
    public async Task Background_service_dispatches_until_stopped()
    {
        var eventType = UniqueEventType();
        var eventId = await WriteEventAsync(eventType);
        var dispatcher = CreateDispatcher(new RecordingConsumer(eventType, "indexer"));

        await dispatcher.StartAsync(CancellationToken.None);
        var publishedAt = await WaitUntilPublishedAsync(eventId, TimeSpan.FromSeconds(20));
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.NotNull(publishedAt);
        Assert.Single(await ReadDeliveryJobsAsync(eventId));
        Assert.True(dispatcher.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Background_service_keeps_running_after_failing_cycles()
    {
        // A database outage must not crash the worker; the next cycle retries.
        await using var unreachableDataSource = NpgsqlDataSource.Create(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1");
        var logger = new ErrorCountingLogger(errorsToWaitFor: 2);
        var dispatcher = new OutboxDispatcher(unreachableDataSource, [], Queues(Jobs.DefaultQueue), Scheduler(),
            logger);

        await dispatcher.StartAsync(CancellationToken.None);
        await logger.WaitAsync(TimeSpan.FromSeconds(30));
        var isRunningAfterFailures = dispatcher.ExecuteTask is { IsCompleted: false };
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.True(isRunningAfterFailures);
        Assert.True(dispatcher.ExecuteTask!.IsCompletedSuccessfully);
    }

    private OutboxDispatcher CreateDispatcher(params IEventConsumer[] consumers) =>
        new(database.DataSource, consumers, Queues(Jobs.DefaultQueue, OtherQueue), Scheduler(),
            NullLogger<OutboxDispatcher>.Instance);

    private JobScheduler Scheduler() => new(new UuidV7Generator(), _clock);

    private static JobExecution Execution(EventDeliveryJob delivery, Guid eventId, NpgsqlConnection connection,
        NpgsqlTransaction transaction) =>
        new(Guid.CreateVersion7(), delivery.JobType,
            JsonSerializer.Serialize(new EventDeliveryPayload(eventId), Jobs.PayloadJson), Attempt: 1,
            CorrelationId: null, connection, transaction);

    private static JobQueues Queues(params string[] queues) => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(queues.Select(queue =>
            KeyValuePair.Create($"{JobQueues.Section}:{queue}", (string?)"1")))
        .Build());

    /// <summary>Runs the consumers' due delivery jobs, on every queue, until none is left.</summary>
    private async Task DrainAsync(params RecordingConsumer[] consumers)
    {
        var handlers = consumers.Select(consumer => (IJobHandler)new EventDeliveryJob(consumer))
            .ToDictionary(handler => handler.JobType);
        foreach (var queue in consumers.Select(consumer => consumer.Queue).Distinct())
        {
            var runner = new JobRunner(queue, database.DataSource, handlers.Values, _clock, new UuidV7Generator(),
                new JobMetrics(TestMeters.Factory, []), NullLogger<JobRunner>.Instance);
            while (await runner.RunNextAsync(handlers, CancellationToken.None)) { }
        }
    }

    private async Task EnqueueAsync(NewJob job)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Scheduler().EnqueueAsync(connection, transaction, job, CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<Guid> WriteEventAsync(string eventType)
    {
        var aggregateId = Guid.CreateVersion7();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new OutboxWriter(new UuidV7Generator()).WriteAsync(connection, transaction, eventType, "Test",
            aggregateId, new { aggregateId }, Guid.CreateVersion7());
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM platform.outbox_events WHERE aggregate_id = @aggregateId", new { aggregateId },
            transaction);
        await transaction.CommitAsync();
        return eventId;
    }

    /// <summary>
    /// Ends a test that leaves its event pending, so it can't take room in a later test's 100-event dispatch batch.
    /// </summary>
    private Task MarkPublishedAsync(Guid eventId) =>
        ExecuteAsync("UPDATE platform.outbox_events SET published_at = now() WHERE id = @eventId", new { eventId });

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<List<DeliveryJob>> ReadDeliveryJobsAsync(Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<DeliveryJob>("""
            SELECT type, queue, status, last_error AS lastError FROM platform.jobs
            WHERE payload->>'eventId' = @eventId ORDER BY type
            """, new { eventId = eventId.ToString() })).ToList();
    }

    private async Task<DateTime?> ReadPublishedAtAsync(Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<DateTime?>(
            "SELECT published_at FROM platform.outbox_events WHERE id = @eventId", new { eventId });
    }

    private async Task<DateTime?> WaitUntilPublishedAsync(Guid eventId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        DateTime? publishedAt;
        while ((publishedAt = await ReadPublishedAtAsync(eventId)) is null && DateTime.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        return publishedAt;
    }

    private Task<bool> IsConsumedAsync(RecordingConsumer consumer, Guid eventId) =>
        HasInboxRowAsync(consumer.ConsumerName, eventId);

    /// <summary>The consumer's own write, in the delivery's transaction: an inbox row under a marker name.</summary>
    private Task<bool> HasMarkerAsync(RecordingConsumer consumer, Guid eventId) =>
        HasInboxRowAsync(consumer.MarkerName, eventId);

    private async Task<bool> HasInboxRowAsync(string consumerName, Guid eventId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM platform.inbox_consumptions
                           WHERE consumer = @consumerName AND event_id = @eventId)
            """,
            new { consumerName, eventId });
    }

    // Unique per test so no test sees another's events.
    private static string UniqueEventType() => $"Test.{Guid.CreateVersion7():N}";

    private sealed record DeliveryJob(string Type, string Queue, string Status, string? LastError);

    /// <summary>
    /// A test consumer; it can write a marker row in the delivery's transaction and fail a set number of times.
    /// </summary>
    private sealed class RecordingConsumer(
        string eventType,
        string role,
        string queue = Jobs.DefaultQueue,
        bool writeMarker = false,
        int failuresBeforeSuccess = 0,
        Func<Task>? onHandle = null) : IEventConsumer
    {
        private int _remainingFailures = failuresBeforeSuccess;

        public List<IntegrationEvent> Received { get; } = [];
        public int CallCount { get; private set; }
        public string ConsumerName { get; } = $"{role}-{eventType}";
        public string MarkerName => $"marker-{ConsumerName}";
        public IReadOnlySet<string> EventTypes { get; } = new HashSet<string> { eventType };
        public string Queue => queue;

        public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
        {
            CallCount++;
            if (onHandle is not null) await onHandle();
            if (writeMarker)
                await delivery.Connection.ExecuteAsync(
                    "INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@MarkerName, @eventId)",
                    new { MarkerName, eventId = delivery.Event.Id }, delivery.Transaction);
            if (_remainingFailures > 0)
            {
                _remainingFailures--;
                throw new InvalidOperationException("transient failure");
            }
            Received.Add(delivery.Event);
        }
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
