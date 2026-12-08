using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.Modules.Engagement;

/// <summary>
/// EVT-04 (ID-05.1, DB-01.4; ST-033): when a user asks for their account to be deleted, their search history and its
/// recording setting are deleted, in the delivery's transaction. Deleting is idempotent, so a redelivery is harmless.
/// </summary>
public sealed class SearchHistoryPurge : IEventConsumer
{
    public const string Name = "engagement.search-history-purge";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { IdentityEvents.AccountDeletionRequested };

    public string Queue => Jobs.DefaultQueue;

    public Task HandleAsync(EventDelivery delivery, CancellationToken ct) =>
        delivery.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM engagement.search_history WHERE user_id = @userId;
            DELETE FROM engagement.search_history_settings WHERE user_id = @userId;
            """, new { userId = UserIdOf(delivery.Event) }, delivery.Transaction, cancellationToken: ct));

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static Guid UserIdOf(IntegrationEvent deletionEvent) =>
        JsonSerializer.Deserialize<AccountDeletionRequestedPayload>(deletionEvent.PayloadJson, PayloadJson)?.UserId
        ?? throw new InvalidOperationException($"Event {deletionEvent.Id} names no userId.");
}
