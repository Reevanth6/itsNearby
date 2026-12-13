using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// EVT-04 (ID-05.1; security review ST-050 S-7, DEC-032): when a user asks for their account to be deleted, their
/// open claims are withdrawn (reason ACCOUNT_DELETED) and their cases closed, and the drafts they created that no
/// one verified are archived. Evidence is kept by the claim retention of OD-11, not the account's 30 days: a decided
/// claim records why ownership was given. It runs again on AccountClosed, published once the user's sessions are
/// deleted, to catch a claim made in between (security review ST-050 S-10). Both events carry userId and requestId
/// (03 §5), read here alike. Under the claimant lock, so no claim is created or attached meanwhile; claim rows are
/// locked in id order (CS-45). A redelivery finds nothing open and changes nothing.
/// </summary>
public sealed class ClaimantDeletion(IIdGenerator ids) : IEventConsumer
{
    public const string Name = "provider.claimant-deletion";
    public const string AccountDeletedReason = "ACCOUNT_DELETED";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal)
        {
            IdentityEvents.AccountDeletionRequested, IdentityEvents.AccountClosed
        };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var userId = UserIdOf(delivery.Event);
        var connection = delivery.Connection;
        await ProviderLocks.LockClaimantAsync(connection, delivery.Transaction, userId, ct);
        var open = await connection.QueryAsync<(Guid Id, string Status)>(new CommandDefinition("""
            SELECT id, status FROM provider.claims
            WHERE claimant_user_id = @userId AND status = ANY(@openStatuses)
            ORDER BY id
            FOR UPDATE
            """, new { userId, openStatuses = ClaimStatuses.Open.ToArray() }, delivery.Transaction,
            cancellationToken: ct));
        foreach (var claim in open)
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE provider.claims SET status = 'WITHDRAWN' WHERE id = @claimId;
                INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, reason_code)
                VALUES (@historyId, @claimId, @from, 'WITHDRAWN', @reason);
                UPDATE provider.verification_cases SET status = 'CLOSED', updated_at = now(), version = version + 1
                WHERE claim_id = @claimId AND status <> 'CLOSED';
                """, new { claimId = claim.Id, from = claim.Status, historyId = ids.NewId(),
                    reason = AccountDeletedReason },
                delivery.Transaction, cancellationToken: ct));
        // A draft is never public (PROV-01); one that no claim verified has no owner but its creator. The businesses
        // trigger (DB-00.14) sets updated_at and bumps version, so an open If-Match editor sees the change.
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now()
            WHERE created_by = @userId AND publication_status = 'DRAFT' AND verification_status <> 'VERIFIED'
            """, new { userId }, delivery.Transaction, cancellationToken: ct));
        // TODO(R0, ST-082): write CLAIM_WITHDRAWN and BUSINESS_ARCHIVED audit events (pseudonymous actor, ARC-05.1).
    }

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static Guid UserIdOf(IntegrationEvent deletionEvent) =>
        JsonSerializer.Deserialize<AccountDeletionRequestedPayload>(deletionEvent.PayloadJson, PayloadJson)?.UserId
        ?? throw new InvalidOperationException($"Event {deletionEvent.Id} names no userId.");
}
