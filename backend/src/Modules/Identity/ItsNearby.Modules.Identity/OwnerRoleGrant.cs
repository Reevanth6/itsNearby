using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// ST-052 design §7 (architect review A-2): when a claim is approved, its claimant becomes OWNER of the business
/// (SM-02, EVT-07). Identity owns role_assignments, so the grant follows the event, not the decision's transaction.
/// The user row is locked first, so a deletion request can't run between the check and the grant; a user who is no
/// longer ACTIVE gets no role, and the skip is audited. Each is audited once: the delivery job records the event in
/// platform.inbox_consumptions in this same transaction, so an event already handled never reaches this method
/// again, and a failed run rolls back its audit row with the inbox row. Should it run twice anyway, the role's
/// unique index (ux_role_scoped_active) inserts nothing.
/// </summary>
public sealed class OwnerRoleGrant(IIdGenerator ids, IAuditLog audit) : IEventConsumer
{
    public const string Name = "identity.owner-role-grant";
    public const string GrantedReason = "CLAIM_APPROVED";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { ProviderEvents.ProviderVerified };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var verified = JsonSerializer.Deserialize<ProviderVerifiedPayload>(delivery.Event.PayloadJson, PayloadJson)
                       ?? throw new InvalidOperationException($"Event {delivery.Event.Id} has no payload.");
        var status = await delivery.Connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT status FROM identity.users WHERE id = @OwnerUserId FOR UPDATE", verified, delivery.Transaction,
            cancellationToken: ct));
        if (status != "ACTIVE")
        {
            await AuditAsync(delivery, verified, AuditActions.RoleGrantSkipped, status ?? "NOT_FOUND", ct);
            return;
        }
        var granted = await delivery.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_by, granted_reason)
            VALUES (@id, @OwnerUserId, 'OWNER', @BusinessId, @DecidedByUserId, @reason)
            ON CONFLICT (user_id, role, coalesce(business_id, '00000000-0000-0000-0000-000000000000'::uuid),
                         coalesce(branch_id, '00000000-0000-0000-0000-000000000000'::uuid))
              WHERE status = 'ACTIVE'
            DO NOTHING
            """, new
        {
            id = ids.NewId(), verified.OwnerUserId, verified.BusinessId, verified.DecidedByUserId,
            reason = GrantedReason
        }, delivery.Transaction, cancellationToken: ct));
        if (granted == 1) await AuditAsync(delivery, verified, AuditActions.RoleGranted, GrantedReason, ct);
    }

    /// <summary>ARC-05.1: the worker acts for the staff member whose approval grants the role.</summary>
    private Task AuditAsync(EventDelivery delivery, ProviderVerifiedPayload verified, string action,
        string reasonCode, CancellationToken ct) =>
        audit.WriteAsync(delivery.Connection, delivery.Transaction, new AuditEntry(action, AuditCategories.Ownership,
            AuditTargets.User, verified.OwnerUserId, AuditActor.Service(verified.DecidedByUserId),
            delivery.Event.CorrelationId)
        {
            BusinessId = verified.BusinessId, ReasonCode = reasonCode,
            Diff = new { role = "OWNER", claimId = verified.ClaimId }
        }, ct);
}
