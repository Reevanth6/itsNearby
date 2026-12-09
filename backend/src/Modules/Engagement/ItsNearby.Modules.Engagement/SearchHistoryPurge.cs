using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.Modules.Engagement;

/// <summary>
/// EVT-04 (ID-05.1, DB-01.4; ST-033): when a user asks for their account to be deleted, their search history is
/// deleted and recording is turned off for good, in the delivery's transaction. The access token outlives the request
/// by up to 15 minutes, so a search made with it in that time must keep nothing: the setting stays as the only row,
/// holding no personal data. Taking the user's history lock first means a recording that was running when the event
/// arrived has committed before the delete reads, so the delete removes it (CS-47). A redelivery is harmless.
/// </summary>
public sealed class SearchHistoryPurge : IEventConsumer
{
    public const string Name = "engagement.search-history-purge";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { IdentityEvents.AccountDeletionRequested };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var userId = UserIdOf(delivery.Event);
        // Its own statement: the delete below then reads after any recording that held the lock has committed.
        await delivery.Connection.ExecuteAsync(new CommandDefinition(
            SearchHistoryStore.LockUserHistory, new { userId }, delivery.Transaction, cancellationToken: ct));
        await delivery.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM engagement.search_history WHERE user_id = @userId;
            INSERT INTO engagement.search_history_settings (user_id, is_recording_enabled) VALUES (@userId, false)
            ON CONFLICT (user_id) DO UPDATE SET is_recording_enabled = false;
            """, new { userId }, delivery.Transaction, cancellationToken: ct));
    }

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static Guid UserIdOf(IntegrationEvent deletionEvent) =>
        JsonSerializer.Deserialize<AccountDeletionRequestedPayload>(deletionEvent.PayloadJson, PayloadJson)?.UserId
        ?? throw new InvalidOperationException($"Event {deletionEvent.Id} names no userId.");
}
