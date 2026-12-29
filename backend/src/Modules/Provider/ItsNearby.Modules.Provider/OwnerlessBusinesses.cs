using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// ID-05.2, D036 (BUG-032, DEC-089): when the last OWNER of a verified business closes their account, the business
/// stays listed as UNMANAGED, without its badge and without the person's data, and can be claimed again. Only on
/// AccountClosed: at AccountDeletionRequested the roles may still stand. A consumer apart from
/// <see cref="ClaimantDeletion"/>, because it locks the business first, as <see cref="VerificationDecider"/> does,
/// and that one the claimant (CS-45). A redelivery finds nothing MANAGED without an owner and changes nothing.
/// </summary>
public sealed class OwnerlessBusinesses(IIdGenerator ids, IClock clock, IAuditLog audit, OutboxWriter outbox,
    IProviderRoles roles) : IEventConsumer
{
    public const string Name = "provider.ownerless-businesses";

    private const string BusinessAggregate = "Business";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { IdentityEvents.AccountClosed };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var userId = JsonSerializer.Deserialize<AccountClosedPayload>(delivery.Event.PayloadJson, PayloadJson)?.UserId
                     ?? throw new InvalidOperationException($"Event {delivery.Event.Id} names no userId.");
        var owned = await roles.OwnershipsEndedByClosureAsync(delivery.Connection, delivery.Transaction, userId, ct);
        // An approval whose role was never given (OwnerRoleGrant skips a closed account), or that commits meanwhile.
        var claimed = await delivery.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT business_id FROM provider.claims
            WHERE claimant_user_id = @userId AND status = ANY(@statuses) AND business_id IS NOT NULL
            """, new { userId, statuses = ClaimStatuses.Open.Append(ClaimStatuses.Approved).ToArray() },
            delivery.Transaction, cancellationToken: ct));
        var leaving = new LeavingOwner(delivery, userId, owned.ToHashSet());
        foreach (var businessId in owned.Concat(claimed).Distinct().Order())
        {
            await ProviderLocks.LockBusinessAsync(delivery.Connection, delivery.Transaction, businessId, ct);
            if (await LockOwnerlessAsync(leaving, businessId, ct) is { } business)
                await UnmanageAsync(leaving, business, ct);
        }
    }

    /// <summary>
    /// The business, its row locked, when it lost its last owner; else null. Its status is read first without a row
    /// lock: ClaimantDeletion may be updating this user's unverified drafts on the same event, in another order.
    /// </summary>
    private async Task<OwnerlessBusiness?> LockOwnerlessAsync(LeavingOwner leaving, Guid businessId,
        CancellationToken ct)
    {
        const string managed = $"""
            SELECT id, publication_status AS publicationStatus, operational_status AS operationalStatus,
                   pending_display_name IS NOT NULL AS hasWaitingName,
                   ({BusinessWebsites.WaitsSql}) AS hasWaitingWebsite
            FROM provider.businesses business
            WHERE id = @businessId AND verification_status = 'VERIFIED' AND management_status = 'MANAGED'
              AND archived_at IS NULL
            """;
        var (connection, transaction) = (leaving.Delivery.Connection, leaving.Delivery.Transaction);
        if (await connection.QuerySingleOrDefaultAsync<OwnerlessBusiness>(new CommandDefinition(managed,
                new { businessId }, transaction, cancellationToken: ct)) is null) return null;
        var business = await connection.QuerySingleOrDefaultAsync<OwnerlessBusiness>(new CommandDefinition(
            managed + " FOR NO KEY UPDATE", new { businessId }, transaction, cancellationToken: ct));
        if (business is null || await roles.HasOwnerAsync(connection, transaction, businessId, ct)) return null;

        var approved = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT claimant_user_id FROM provider.claims
            WHERE business_id = @businessId AND status = 'APPROVED'
            """, new { businessId }, transaction, cancellationToken: ct))).ToList();
        if (!leaving.Owned.Contains(businessId) && !approved.Contains(leaving.UserId)) return null;
        // S-7, A-7: a new owner was approved and OwnerRoleGrant hasn't run yet; this event is late.
        return await roles.IsOwnerGrantPendingAsync(connection, transaction, businessId, approved, ct)
            ? null
            : business;
    }

    private async Task UnmanageAsync(LeavingOwner leaving, OwnerlessBusiness business, CancellationToken ct)
    {
        var (connection, transaction) = (leaving.Delivery.Connection, leaving.Delivery.Transaction);
        // Never published: nothing public, and nobody could find it to claim it (as ClaimantDeletion's drafts).
        var isArchiving = business.IsRemoved;
        var parameters = new
        {
            business.Id, now = clock.UtcNow.UtcDateTime, isArchiving, reason = ClaimantDeletion.AccountDeletedReason,
            verificationId = ids.NewId(), managementId = ids.NewId()
        };
        // SM-03 (VERIFIED to REVOKED, MANAGED to UNMANAGED) and SM-11; verified_at stays ("Previously verified").
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses
            SET verification_status = 'REVOKED', management_status = 'UNMANAGED', management_changed_at = @now,
                publication_status = CASE WHEN @isArchiving THEN 'ARCHIVED' ELSE publication_status END,
                archived_at = CASE WHEN @isArchiving THEN @now ELSE archived_at END
            WHERE id = @Id;
            INSERT INTO provider.business_status_history
              (id, business_id, dimension, from_status, to_status, reason_code, occurred_at)
            VALUES (@verificationId, @Id, 'VERIFICATION', 'VERIFIED', 'REVOKED', @reason, @now),
                   (@managementId, @Id, 'MANAGEMENT', 'MANAGED', 'UNMANAGED', @reason, @now);
            UPDATE provider.branches SET data_stale_since = @now WHERE business_id = @Id AND archived_at IS NULL;
            """, parameters, transaction, cancellationToken: ct));
        await ClearLiveStatusesAsync(leaving.Delivery, business.Id, ct);
        // S-2: never public (SM-04), but the next owner could read its exact place. By its status: a branch we seeded
        // is public without a published_at.
        var archived = await connection.QueryAsync<(Guid Id, string From)>(new CommandDefinition("""
            WITH unpublished AS (
              SELECT id, status FROM provider.branches
              WHERE business_id = @Id AND status IN ('DRAFT', 'PENDING_VERIFICATION') ORDER BY id FOR UPDATE)
            UPDATE provider.branches branch SET status = 'ARCHIVED', archived_at = @now
            FROM unpublished WHERE branch.id = unpublished.id
            RETURNING branch.id, unpublished.status
            """, parameters, transaction, cancellationToken: ct));
        var scrubbed = await OwnerDataScrub.ApplyAsync(leaving.Delivery, [business.Id], ct);
        await RecordAsync(leaving, business, archived.AsList(), scrubbed, ct);
    }

    /// <summary>
    /// SM-11: nobody says "available now" for the shop any more; each status goes to the history. A row at a time, as
    /// its id is a UUIDv7 made here; a business has at most <c>MaxBranchesPerBusiness</c> of them.
    /// </summary>
    private async Task ClearLiveStatusesAsync(EventDelivery delivery, Guid businessId, CancellationToken ct)
    {
        var cleared = await delivery.Connection.QueryAsync<ClearedLiveStatus>(new CommandDefinition("""
            DELETE FROM provider.branch_live_status
            WHERE branch_id IN (SELECT id FROM provider.branches WHERE business_id = @businessId)
            RETURNING branch_id AS branchId, status, set_by AS setBy, set_at AS setAt, expires_at AS expiresAt
            """, new { businessId }, delivery.Transaction, cancellationToken: ct));
        foreach (var status in cleared)
            await delivery.Connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO provider.live_status_history
                  (id, branch_id, status, set_by, set_at, expires_at, cleared_reason)
                VALUES (@id, @BranchId, @Status, @SetBy, @SetAt, @ExpiresAt, 'UNMANAGED')
                """, new
            {
                id = ids.NewId(), status.BranchId, status.Status, status.SetBy, status.SetAt, status.ExpiresAt
            }, delivery.Transaction, cancellationToken: ct));
    }

    private async Task RecordAsync(LeavingOwner leaving, OwnerlessBusiness business,
        IReadOnlyList<(Guid Id, string From)> archivedBranches, ScrubbedCounts scrubbed, CancellationToken ct)
    {
        await WriteAuditAsync(leaving, business.Id, AuditActions.BusinessUnmanaged, new
        {
            from = ManagementStatuses.Managed, to = ManagementStatuses.Unmanaged,
            verificationFrom = VerificationStatuses.Verified, verificationTo = VerificationStatuses.Revoked,
            contactCount = scrubbed.Contacts, addressCount = scrubbed.PrivateAddresses,
            phoneHistoryCount = scrubbed.PhoneHistories
        }, ct);
        if (business.IsRemoved)
            await WriteAuditAsync(leaving, business.Id, AuditActions.BusinessArchived, null, ct);
        if (business.HasWaitingName)
            await WriteAuditAsync(leaving, business.Id, AuditActions.BusinessRenameDropped, null, ct);
        if (business.HasWaitingWebsite)
            await WriteAuditAsync(leaving, business.Id, AuditActions.BusinessWebsiteDropped, null, ct);
        foreach (var branch in archivedBranches)
            await audit.WriteAsync(leaving.Delivery.Connection, leaving.Delivery.Transaction, new AuditEntry(
                AuditActions.BranchArchived, AuditCategories.Ownership, AuditTargets.Branch, branch.Id, leaving.Actor,
                leaving.CorrelationId)
            {
                BusinessId = business.Id, BranchId = branch.Id, ReasonCode = ClaimantDeletion.AccountDeletedReason,
                Diff = new { from = branch.From, to = BranchStatuses.Archived }
            }, ct);
        await outbox.WriteAsync(leaving.Delivery.Connection, leaving.Delivery.Transaction,
            ProviderEvents.BusinessManagementChanged, BusinessAggregate, business.Id,
            new BusinessManagementChangedPayload(business.Id, ManagementStatuses.Managed, ManagementStatuses.Unmanaged,
                ClaimantDeletion.AccountDeletedReason), leaving.CorrelationId, actorUserId: leaving.UserId);
    }

    private Task WriteAuditAsync(LeavingOwner leaving, Guid businessId, string action, object? diff,
        CancellationToken ct) =>
        audit.WriteAsync(leaving.Delivery.Connection, leaving.Delivery.Transaction, new AuditEntry(action,
            AuditCategories.Ownership, AuditTargets.Business, businessId, leaving.Actor, leaving.CorrelationId)
        {
            BusinessId = businessId, ReasonCode = ClaimantDeletion.AccountDeletedReason, Diff = diff
        }, ct);

    /// <summary>ARC-05.1: the worker acts for the user who asked, their id now pseudonymous.</summary>
    private sealed record LeavingOwner(EventDelivery Delivery, Guid UserId, IReadOnlySet<Guid> Owned)
    {
        public AuditActor Actor { get; } = AuditActor.Service(UserId);

        public Guid CorrelationId => Delivery.Event.CorrelationId;
    }

    private sealed record OwnerlessBusiness(Guid Id, string PublicationStatus, string OperationalStatus,
        bool HasWaitingName, bool HasWaitingWebsite)
    {
        /// <summary>By the rule the "delete my account" page tells the owner of (ST-115 design §3.2).</summary>
        public bool IsRemoved => AccountClosurePreview.OutcomeWithoutOwner(PublicationStatus, OperationalStatus)
                                 == ClosureOutcomes.Removed;
    }

    private sealed record ClearedLiveStatus(Guid BranchId, string Status, Guid SetBy, DateTime SetAt,
        DateTime ExpiresAt);
}
