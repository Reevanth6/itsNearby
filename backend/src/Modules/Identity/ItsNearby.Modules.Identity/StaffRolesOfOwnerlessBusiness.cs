using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// DEC-052 item 7 (BUG-032 design §6): when a business loses its last owner, the roles that owner's staff hold on it
/// end, so they have no rights on the next owner's business. Only roles given before the event: a late run can't touch
/// the next owner's staff. A redelivery finds none ACTIVE and changes nothing.
/// </summary>
public sealed class StaffRolesOfOwnerlessBusiness(IAuditLog audit) : IEventConsumer
{
    public const string Name = "identity.ownerless-business-roles";
    public const string RevokedReason = "BUSINESS_UNMANAGED";

    private const string Unmanaged = "UNMANAGED";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { ProviderEvents.BusinessManagementChanged };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var changed = JsonSerializer.Deserialize<BusinessManagementChangedPayload>(delivery.Event.PayloadJson,
                          PayloadJson)
                      ?? throw new InvalidOperationException($"Event {delivery.Event.Id} has no payload.");
        if (changed.To != Unmanaged) return;
        var revoked = await delivery.Connection.QueryAsync<(Guid UserId, string Role, Guid BranchId)>(
            new CommandDefinition("""
                UPDATE identity.role_assignments
                SET status = @revoked, revoked_at = now(), revoke_reason = @reason
                WHERE business_id = @BusinessId AND role = ANY(@staffRoles) AND status = @active
                  AND created_at <= @occurredAt
                RETURNING user_id, role, branch_id
                """, new
            {
                changed.BusinessId, revoked = RoleAssignmentStatus.Revoked, active = RoleAssignmentStatus.Active,
                reason = RevokedReason, occurredAt = delivery.Event.OccurredAt,
                staffRoles = new[] { ProviderRoleNames.BranchManager, ProviderRoleNames.CatalogEditor }
            }, delivery.Transaction, cancellationToken: ct));
        foreach (var assignment in revoked)
            await audit.WriteAsync(delivery.Connection, delivery.Transaction, new AuditEntry(AuditActions.RoleRevoked,
                AuditCategories.Ownership, AuditTargets.User, assignment.UserId,
                AuditActor.Service(delivery.Event.ActorUserId), delivery.Event.CorrelationId)
            {
                BusinessId = changed.BusinessId, BranchId = assignment.BranchId, ReasonCode = RevokedReason,
                Diff = new { role = assignment.Role }
            }, ct);
    }
}
