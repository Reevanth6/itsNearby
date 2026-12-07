namespace ItsNearby.Contracts;

/// <summary>Outbox event envelope (ARC-04.2). Payload records are versioned per type.</summary>
public sealed record IntegrationEvent(
    Guid Id,
    string Type,
    int Version,
    string AggregateType,
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    Guid CorrelationId,
    Guid? CausationId,
    Guid? ActorUserId,
    string PayloadJson);

