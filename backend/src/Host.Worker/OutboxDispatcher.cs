using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// Polls platform.outbox_events and fans each event out to its consumers (ARC-04.3, ARC-04.5):
/// - Lease with FOR UPDATE SKIP LOCKED so worker replicas can share the work.
/// - For each consumer of the event's type, queue a delivery job on the consumer's queue
///   (<see cref="EventDeliveries"/>) in the same transaction that marks the event published. The job runner then
///   delivers it, deduplicated through platform.inbox_consumptions (ARC-04.4), and retries a failing consumer
///   alone, with backoff, then dead-letters it. One slow or failing consumer never holds up another or the outbox.
/// An event nobody consumes is marked published. A failed cycle rolls back whole; its events stay pending.
/// </summary>
public sealed class OutboxDispatcher : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly NpgsqlDataSource _dataSource;
    private readonly ILookup<string, IEventConsumer> _consumersByEventType;
    private readonly JobScheduler _jobScheduler;
    private readonly ILogger<OutboxDispatcher> _logger;
    private readonly PollPacer _pacer;

    public OutboxDispatcher(NpgsqlDataSource dataSource, IEnumerable<IEventConsumer> consumers, JobQueues queues,
        JobScheduler jobScheduler, ILogger<OutboxDispatcher> logger)
    {
        var consumerList = consumers.ToList();
        queues.EnsureRunsQueuesOf(consumerList);
        EnsureUniqueNames(consumerList);
        _dataSource = dataSource;
        _consumersByEventType = consumerList
            .SelectMany(consumer => consumer.EventTypes, (consumer, eventType) => (consumer, eventType))
            .ToLookup(pair => pair.eventType, pair => pair.consumer);
        _jobScheduler = jobScheduler;
        _logger = logger;
        _pacer = new PollPacer(logger, "Outbox dispatch cycle", PollInterval);
    }

    /// <summary>The clock of the waits between cycles; tests replace it.</summary>
    internal TimeProvider WaitTimeProvider { get; init; } = TimeProvider.System;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await DispatchSafelyAsync(stoppingToken);
            await _pacer.WaitForNextPollAsync(WaitTimeProvider, stoppingToken);
        }
    }

    /// <summary>
    /// Runs one cycle and never throws: a database outage or a shutdown must not crash the worker. The next cycle
    /// retries, after a longer wait for each failure in a row (<see cref="PollPacer"/>).
    /// </summary>
    internal async Task DispatchSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await DispatchBatchAsync(stoppingToken);
            _pacer.RecordSuccess();
        }
        catch (OperationCanceledException)
        {
            // Shutdown during a cycle: the open transaction rolls back and the events stay pending.
            _logger.LogInformation("Outbox dispatch cycle cancelled");
        }
        catch (Exception exception)
        {
            _pacer.RecordFailure(exception);
        }
    }

    /// <summary>One dispatch cycle. Internal so integration tests can run a single deterministic cycle.</summary>
    internal async Task DispatchBatchAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var pendingEvents = (await connection.QueryAsync<PendingEvent>(new CommandDefinition("""
            SELECT id, type, correlation_id AS correlationId, traceparent FROM platform.outbox_events
            WHERE published_at IS NULL AND available_at <= now()
            ORDER BY id FOR UPDATE SKIP LOCKED LIMIT @BatchSize
            """, new { BatchSize }, transaction, cancellationToken: cancellationToken))).ToList();
        // ST-082 (A-2): an empty poll makes no span; a batch's span links to each event's request.
        if (pendingEvents.Count == 0) return;
        using var activity = TraceContexts.StartLinked("outbox dispatch",
            pendingEvents.Select(pendingEvent => pendingEvent.Traceparent));
        activity?.SetTag("outbox.events", pendingEvents.Count);

        foreach (var pendingEvent in pendingEvents)
        {
            foreach (var consumer in _consumersByEventType[pendingEvent.Type])
            {
                var delivery = EventDeliveries.NewJobFor(consumer, pendingEvent.Id, pendingEvent.CorrelationId,
                    pendingEvent.Traceparent);
                await _jobScheduler.EnqueueAsync(connection, transaction, delivery, cancellationToken);
            }
        }
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE platform.outbox_events SET published_at = now() WHERE id = ANY(@ids)",
            new { ids = pendingEvents.Select(pendingEvent => pendingEvent.Id).ToArray() }, transaction,
            cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>A consumer's name keys its inbox rows and job type: two with one name would share them.</summary>
    private static void EnsureUniqueNames(IEnumerable<IEventConsumer> consumers)
    {
        var duplicateName = consumers.GroupBy(consumer => consumer.ConsumerName)
            .Where(group => group.Count() > 1).Select(group => group.Key).FirstOrDefault();
        if (duplicateName is not null)
            throw new InvalidOperationException($"Two event consumers are named '{duplicateName}'.");
    }

    private sealed record PendingEvent(Guid Id, string Type, Guid CorrelationId, string? Traceparent);
}
