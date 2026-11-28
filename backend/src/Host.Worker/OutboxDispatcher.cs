using Dapper;
using ItsNearby.Contracts;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// Polls platform.outbox_events and fans events out to in-process handlers (ARC-04.3..04.5).
/// - Lease with FOR UPDATE SKIP LOCKED so worker replicas can share the work.
/// - Each consumer is deduplicated through platform.inbox_consumptions (ARC-04.4).
/// - Failures back off exponentially: min(2^attempts × 5 s, 30 min). After 10 attempts the event goes to dead_letters.
/// </summary>
public sealed class OutboxDispatcher(
    NpgsqlDataSource dataSource,
    IEnumerable<IIntegrationEventHandler> handlers,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private const int MaxAttempts = 10;
    private const double BackoffBaseSeconds = 5;
    private const double MaxBackoffSeconds = 1800;
    private const int MaxJitterSeconds = 5;
    private const string HandlerSavepoint = "outbox_handler";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var handlersByEventType = handlers.ToLookup(handler => handler.EventType);
        while (!stoppingToken.IsCancellationRequested)
        {
            await DispatchSafelyAsync(handlersByEventType, stoppingToken);
            await WaitForNextPollAsync(stoppingToken);
        }
    }

    /// <summary>
    /// Runs one cycle and never throws: a database outage or a shutdown must not crash the worker.
    /// The next cycle retries (ARC-04.5).
    /// </summary>
    internal async Task DispatchSafelyAsync(ILookup<string, IIntegrationEventHandler> handlersByEventType,
        CancellationToken stoppingToken)
    {
        try
        {
            await DispatchBatchAsync(handlersByEventType, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutdown during a cycle: the open transaction rolls back and the events stay pending.
            logger.LogInformation("Outbox dispatch cycle cancelled");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Outbox dispatch cycle failed");
        }
    }

    /// <summary>One dispatch cycle. Internal so integration tests can run a single deterministic cycle.</summary>
    internal async Task DispatchBatchAsync(ILookup<string, IIntegrationEventHandler> handlersByEventType,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var pendingRows = (await connection.QueryAsync<OutboxRow>(
            "SELECT id, type, version, aggregate_type AS AggregateType, aggregate_id AS AggregateId, " +
            "occurred_at AS OccurredAt, correlation_id AS CorrelationId, causation_id AS CausationId, " +
            "actor_user_id AS ActorUserId, payload::text AS Payload, attempts " +
            "FROM platform.outbox_events WHERE published_at IS NULL AND available_at <= now() " +
            "ORDER BY id FOR UPDATE SKIP LOCKED LIMIT @BatchSize", new { BatchSize }, transaction)).ToList();

        foreach (var row in pendingRows)
        {
            try
            {
                await DeliverToHandlersAsync(connection, transaction, row, handlersByEventType[row.Type], cancellationToken);
                await connection.ExecuteAsync("UPDATE platform.outbox_events SET published_at = now() WHERE id = @id",
                    new { id = row.Id }, transaction);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Real shutdown: roll the whole batch back; every event stays pending for the next worker.
                throw;
            }
            catch (Exception exception)
            {
                // Includes a handler's own timeout (TaskCanceledException without shutdown): retry with backoff.
                logger.LogWarning(exception, "Event {EventId} ({Type}) failed, attempt {Attempt}",
                    row.Id, row.Type, row.Attempts + 1);
                await RecordFailureAsync(connection, transaction, row, exception);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task DeliverToHandlersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        OutboxRow row, IEnumerable<IIntegrationEventHandler> eventHandlers, CancellationToken cancellationToken)
    {
        var integrationEvent = new IntegrationEvent(row.Id, row.Type, row.Version, row.AggregateType, row.AggregateId,
            new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)), row.CorrelationId,
            row.CausationId, row.ActorUserId, row.Payload);

        foreach (var handler in eventHandlers)
        {
            // Savepoint per handler: if the handler fails, its inbox row is rolled back, so the retry calls it again.
            // Handlers that already succeeded keep their row and are not called twice (ARC-04.4, ARC-04.5).
            await transaction.SaveAsync(HandlerSavepoint, cancellationToken);
            var isFirstDelivery = await connection.ExecuteAsync(
                "INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@consumer, @eventId) " +
                "ON CONFLICT DO NOTHING",
                new { consumer = handler.ConsumerName, eventId = row.Id }, transaction) == 1;
            if (!isFirstDelivery)
                continue;

            try
            {
                await handler.HandleAsync(integrationEvent, cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(HandlerSavepoint, CancellationToken.None);
                throw;
            }
        }
    }

    private static async Task RecordFailureAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        OutboxRow row, Exception exception)
    {
        var attempts = (short)(row.Attempts + 1);
        if (attempts >= MaxAttempts)
        {
            await connection.ExecuteAsync(
                "INSERT INTO platform.dead_letters (id, source, source_id, payload, error) " +
                "VALUES (gen_random_uuid(), 'OUTBOX', @id, @payload::jsonb, @error); " +
                "UPDATE platform.outbox_events SET published_at = now(), attempts = @attempts, last_error = @error WHERE id = @id",
                new { id = row.Id, payload = row.Payload, error = exception.Message, attempts }, transaction);
            return;
        }

        var backoffSeconds = Math.Min(Math.Pow(2, attempts) * BackoffBaseSeconds, MaxBackoffSeconds);
        var backoff = TimeSpan.FromSeconds(backoffSeconds + Random.Shared.Next(0, MaxJitterSeconds));
        await connection.ExecuteAsync(
            "UPDATE platform.outbox_events SET attempts = @attempts, last_error = @error, " +
            "available_at = now() + @backoff WHERE id = @id",
            new { id = row.Id, attempts, error = exception.Message, backoff }, transaction);
    }

    private static async Task WaitForNextPollAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(PollInterval, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop condition ends the service.
        }
    }

    private sealed record OutboxRow(Guid Id, string Type, short Version, string AggregateType, Guid AggregateId,
        DateTime OccurredAt, Guid CorrelationId, Guid? CausationId, Guid? ActorUserId, string Payload, short Attempts);
}
