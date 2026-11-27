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
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var byType = handlers.ToLookup(h => h.EventType);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchBatchAsync(byType, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Outbox dispatch cycle failed");
            }
            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task DispatchBatchAsync(ILookup<string, IIntegrationEventHandler> byType, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var rows = (await conn.QueryAsync<OutboxRow>(
            "SELECT id, type, version, aggregate_type AS AggregateType, aggregate_id AS AggregateId, " +
            "occurred_at AS OccurredAt, correlation_id AS CorrelationId, causation_id AS CausationId, " +
            "actor_user_id AS ActorUserId, payload::text AS Payload, attempts " +
            "FROM platform.outbox_events WHERE published_at IS NULL AND available_at <= now() " +
            "ORDER BY id FOR UPDATE SKIP LOCKED LIMIT @BatchSize", new { BatchSize }, tx)).ToList();

        foreach (var row in rows)
        {
            var evt = new IntegrationEvent(row.Id, row.Type, row.Version, row.AggregateType, row.AggregateId,
                new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)),row.CorrelationId, row.CausationId, row.ActorUserId, row.Payload);
            try
            {
                foreach (var handler in byType[row.Type])
                {
                    var inserted = await conn.ExecuteAsync(
                        "INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@c, @e) ON CONFLICT DO NOTHING",
                        new { c = handler.ConsumerName, e = row.Id }, tx);
                    if (inserted == 1) await handler.HandleAsync(evt, ct);
                }
                await conn.ExecuteAsync("UPDATE platform.outbox_events SET published_at = now() WHERE id = @id",
                    new { id = row.Id }, tx);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Event {EventId} ({Type}) failed, attempt {Attempt}", row.Id, row.Type, row.Attempts + 1);
                await RecordFailureAsync(conn, tx, row, ex);
            }
        }

        await tx.CommitAsync(ct);
    }

    private static async Task RecordFailureAsync(NpgsqlConnection conn, NpgsqlTransaction tx, OutboxRow row, Exception ex)
    {
        var attempts = row.Attempts + 1;
        if (attempts >= MaxAttempts)
        {
            await conn.ExecuteAsync(
                "INSERT INTO platform.dead_letters (id, source, source_id, payload, error) " +
                "VALUES (gen_random_uuid(), 'OUTBOX', @id, @payload::jsonb, @error); " +
                "UPDATE platform.outbox_events SET published_at = now(), attempts = @attempts, last_error = @error WHERE id = @id",
                new { id = row.Id, payload = row.Payload, error = ex.Message, attempts = (short)attempts }, tx);
            return;
        }
        var backoff = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempts) * 5, 1800) + Random.Shared.Next(0, 5));
        await conn.ExecuteAsync(
            "UPDATE platform.outbox_events SET attempts = @attempts, last_error = @error, " +
            "available_at = now() + @backoff WHERE id = @id",
            new { id = row.Id, attempts = (short)attempts, error = ex.Message, backoff }, tx);
    }

    private sealed record OutboxRow(Guid Id, string Type, short Version, string AggregateType, Guid AggregateId,
        DateTime OccurredAt, Guid CorrelationId, Guid? CausationId, Guid? ActorUserId, string Payload, short Attempts);
}
