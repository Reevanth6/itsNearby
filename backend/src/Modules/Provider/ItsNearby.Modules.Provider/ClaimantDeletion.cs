using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// EVT-04 (ID-05.1; security review ST-050 S-7, DEC-032): when a user asks for their account to be deleted, their open
/// claims are withdrawn (reason ACCOUNT_DELETED) and their cases closed, one never sent in losing its note at once and
/// its papers with the next daily run (DEC-100), and the drafts they created that no one verified are archived.
/// Evidence is kept by the claim retention of OD-11, not the account's 30 days: a decided claim records why ownership
/// was given. It runs again on AccountClosed, published once the user's sessions are deleted, to catch a claim made in
/// between (security review ST-050 S-10). What they prepared for a listing decided nothing, so it goes at once,
/// whatever the claim's status (ST-119 design §4.6). Both events carry userId and requestId (03 §5), read here alike.
/// Under the claimant lock, so no claim is created or attached meanwhile; claim rows are locked in id order (CS-45).
/// The user's address look-up counts (ST-051) are deleted too: they hold the user's id and nothing else needs them. A
/// redelivery finds nothing open and changes nothing.
/// </summary>
public sealed class ClaimantDeletion(IIdGenerator ids, IAuditLog audit) : IEventConsumer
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
        var open = await connection.QueryAsync<(Guid Id, string Status, Guid BusinessId)>(new CommandDefinition("""
            SELECT id, status, business_id FROM provider.claims
            WHERE claimant_user_id = @userId AND status = ANY(@openStatuses)
            ORDER BY id
            FOR UPDATE
            """, new { userId, openStatuses = ClaimStatuses.Open.ToArray() }, delivery.Transaction,
            cancellationToken: ct));
        var deletion = new DeletionAudit(delivery, userId);
        foreach (var claim in open)
        {
            await connection.ExecuteAsync(new CommandDefinition($"""
                UPDATE provider.claims SET status = 'WITHDRAWN', {ClaimRetention.ForgetUnsentSql} WHERE id = @claimId;
                INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, reason_code)
                VALUES (@historyId, @claimId, @from, 'WITHDRAWN', @reason);
                UPDATE provider.verification_cases SET status = 'CLOSED', updated_at = now(), version = version + 1
                WHERE claim_id = @claimId AND status <> 'CLOSED';
                """, new
            {
                claimId = claim.Id, from = claim.Status, historyId = ids.NewId(),
                reason = AccountDeletedReason
            },
                delivery.Transaction, cancellationToken: ct));
            await WriteAuditAsync(deletion, new AuditEntry(AuditActions.ClaimWithdrawn, AuditCategories.Ownership,
                AuditTargets.Claim, claim.Id, deletion.Actor, deletion.CorrelationId)
            {
                BusinessId = claim.BusinessId, ReasonCode = AccountDeletedReason,
                Diff = new { from = claim.Status, to = ClaimStatuses.Withdrawn }
            }, ct);
        }
        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM provider.claim_listing_drafts draft USING provider.claims claim
            WHERE claim.id = draft.claim_id AND claim.claimant_user_id = @userId
            """, new { userId }, delivery.Transaction, cancellationToken: ct));
        // A draft is never public (PROV-01); one that no claim verified has no owner but its creator. It is the
        // creator rule's draft (S-13, security code review C-4): a business ever VERIFIED, or REVOKED since, is no
        // longer the creator's to archive. The businesses trigger (DB-00.14) sets updated_at and bumps version, so an
        // open If-Match editor sees the change.
        var archived = await connection.QueryAsync<Guid>(new CommandDefinition("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now()
            WHERE created_by = @userId AND publication_status = 'DRAFT'
              AND verification_status <> ALL(@ending)
            RETURNING id
            """, new { userId, ending = ProviderScope.CreatorEndingVerifications }, delivery.Transaction,
            cancellationToken: ct));
        foreach (var businessId in archived)
            await WriteAuditAsync(deletion, new AuditEntry(AuditActions.BusinessArchived, AuditCategories.Ownership,
                AuditTargets.Business, businessId, deletion.Actor, deletion.CorrelationId)
            {
                BusinessId = businessId, ReasonCode = AccountDeletedReason
            }, ct);
        // AC-ID-05.a (BUG-032, S-3): an archived draft keeps no phone number or home address, one the user had archived
        // before included.
        var leftBehind = await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM provider.businesses
            WHERE created_by = @userId AND publication_status = 'ARCHIVED' AND verification_status <> ALL(@ending)
            ORDER BY id FOR NO KEY UPDATE
            """, new { userId, ending = ProviderScope.CreatorEndingVerifications }, delivery.Transaction,
            cancellationToken: ct));
        await OwnerDataScrub.ApplyAsync(delivery, leftBehind.AsList(), ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.geocode_request_counts WHERE user_id = @userId", new { userId },
            delivery.Transaction, cancellationToken: ct));
    }

    private Task WriteAuditAsync(DeletionAudit deletion, AuditEntry entry, CancellationToken ct) =>
        audit.WriteAsync(deletion.Delivery.Connection, deletion.Delivery.Transaction, entry, ct);

    /// <summary>
    /// ARC-05.1: the worker acts for the user who asked (their id, pseudonymous once anonymised), under the
    /// deletion request's correlation id.
    /// </summary>
    private sealed record DeletionAudit(EventDelivery Delivery, Guid UserId)
    {
        public AuditActor Actor { get; } = AuditActor.Service(UserId);

        public Guid CorrelationId => Delivery.Event.CorrelationId;
    }

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static Guid UserIdOf(IntegrationEvent deletionEvent) =>
        JsonSerializer.Deserialize<AccountDeletionRequestedPayload>(deletionEvent.PayloadJson, PayloadJson)?.UserId
        ?? throw new InvalidOperationException($"Event {deletionEvent.Id} names no userId.");
}
