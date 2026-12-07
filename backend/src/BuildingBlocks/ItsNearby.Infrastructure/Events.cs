using Dapper;
using ItsNearby.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>An outbox event as its consumer receives it, with the transaction its writes go in.</summary>
public sealed record EventDelivery(IntegrationEvent Event, NpgsqlConnection Connection, NpgsqlTransaction Transaction);

/// <summary>
/// A module's consumer of outbox events (ARC-04.4, ARC-04.5). The outbox dispatcher gives each consumer its own job
/// per event, on the consumer's queue (ARC-04.7), so a failing or slow consumer is retried alone and never holds up
/// another. The consumer writes through <see cref="EventDelivery.Connection"/> and
/// <see cref="EventDelivery.Transaction"/>: they commit with its inbox row and the job's success, so its database
/// work happens exactly once. Work outside the database must be idempotent: a failed attempt is retried.
/// </summary>
public interface IEventConsumer
{
    /// <summary>Stable: it keys the inbox (platform.inbox_consumptions) and names the consumer's job type.</summary>
    string ConsumerName { get; }

    IReadOnlySet<string> EventTypes { get; }

    /// <summary>The ARC-04.7 queue its jobs run on. The worker refuses to start without a runner for it.</summary>
    string Queue { get; }

    Task HandleAsync(EventDelivery delivery, CancellationToken ct);
}

/// <summary>The jobs that carry outbox events to their consumers (ARC-04.5).</summary>
public static class EventDeliveries
{
    /// <summary>
    /// One job type per consumer, so a worker leases only the deliveries of consumers it has: during a rolling
    /// deploy an older worker leaves a newer consumer's jobs alone.
    /// </summary>
    public static string JobTypeFor(IEventConsumer consumer) => $"event.{consumer.ConsumerName}";

    /// <summary>
    /// The delivery of one event to one consumer. The dedup key keeps a second dispatch of the same event (after a
    /// rolled-back batch) from queueing a second job while the first is active; the inbox covers the rest.
    /// </summary>
    public static NewJob NewJobFor(IEventConsumer consumer, Guid eventId, Guid correlationId) =>
        new(JobTypeFor(consumer), new EventDeliveryPayload(eventId), DedupKey: $"{JobTypeFor(consumer)}:{eventId}",
            CorrelationId: correlationId, Queue: consumer.Queue);

    /// <summary>Registers a consumer and the job handler that delivers its events (ARC-04.5).</summary>
    public static IServiceCollection AddEventConsumer<TConsumer>(this IServiceCollection services)
        where TConsumer : class, IEventConsumer =>
        services.AddSingleton<TConsumer>()
            .AddSingleton<IEventConsumer>(provider => provider.GetRequiredService<TConsumer>())
            .AddSingleton<IJobHandler>(provider => new EventDeliveryJob(provider.GetRequiredService<TConsumer>()));
}

/// <summary>The job payload: only the event's id; the event itself is read from the outbox when the job runs.</summary>
public sealed record EventDeliveryPayload(Guid EventId);

/// <summary>
/// Delivers one event to one consumer (ARC-04.4): records the consumption in the inbox, then calls the consumer, all
/// in the job's transaction. If the consumer fails, the inbox row rolls back with its writes and the job runner
/// retries with backoff, then dead-letters (ARC-04.5).
/// </summary>
public sealed class EventDeliveryJob(IEventConsumer consumer) : IJobHandler
{
    public string JobType { get; } = EventDeliveries.JobTypeFor(consumer);

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var eventId = job.PayloadAs<EventDeliveryPayload>().EventId;
        var isFirstDelivery = await job.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO platform.inbox_consumptions (consumer, event_id) VALUES (@consumer, @eventId)
            ON CONFLICT DO NOTHING
            """, new { consumer = consumer.ConsumerName, eventId }, job.Transaction, cancellationToken: ct)) == 1;
        if (!isFirstDelivery) return;

        var row = await job.Connection.QuerySingleOrDefaultAsync<OutboxRow>(new CommandDefinition("""
            SELECT id, type, version::int AS version, aggregate_type AS aggregateType, aggregate_id AS aggregateId,
                   occurred_at AS occurredAt, correlation_id AS correlationId, causation_id AS causationId,
                   actor_user_id AS actorUserId, payload::text AS payload
            FROM platform.outbox_events WHERE id = @eventId
            """, new { eventId }, job.Transaction, cancellationToken: ct))
            ?? throw new InvalidOperationException($"Outbox event {eventId} is no longer stored.");
        var integrationEvent = new IntegrationEvent(row.Id, row.Type, row.Version, row.AggregateType, row.AggregateId,
            new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)), row.CorrelationId,
            row.CausationId, row.ActorUserId, row.Payload);
        await consumer.HandleAsync(new EventDelivery(integrationEvent, job.Connection, job.Transaction), ct);
    }

    private sealed record OutboxRow(Guid Id, string Type, int Version, string AggregateType, Guid AggregateId,
        DateTime OccurredAt, Guid CorrelationId, Guid? CausationId, Guid? ActorUserId, string Payload);
}
