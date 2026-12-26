using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.Modules.Identity;

/// <summary>Identity's answer to <see cref="IProviderRoles"/>, from its own table.</summary>
public sealed class ProviderRoles : IProviderRoles
{
    public async Task<IReadOnlyList<ProviderRole>> RolesOnAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, Guid businessId, CancellationToken ct) =>
        (await connection.QueryAsync<ProviderRole>(new CommandDefinition("""
            SELECT role, branch_id AS branchId FROM identity.role_assignments
            WHERE user_id = @userId AND business_id = @businessId AND status = @active
            ORDER BY role, branch_id
            """, new { userId, businessId, active = RoleAssignmentStatus.Active }, transaction,
            cancellationToken: ct))).ToList();

    public Task<bool> HoldsLocationRoleAsync(DbConnection connection, Guid userId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @userId AND role = ANY(@roles) AND status = @active)
            """, new
        {
            userId,
            roles = new[] { ProviderRoleNames.Owner, ProviderRoleNames.BranchManager },
            active = RoleAssignmentStatus.Active
        }, cancellationToken: ct));

    public Task<bool> HasOwnerAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
        CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE business_id = @businessId AND role = @owner AND status = @active)
            """, new { businessId, owner = ProviderRoleNames.Owner, active = RoleAssignmentStatus.Active },
            transaction, cancellationToken: ct));

    public async Task<IReadOnlySet<Guid>> OwnedByOthersAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT business_id FROM identity.role_assignments
            WHERE business_id = ANY(@businessIds) AND user_id <> @userId AND role = @owner AND status = @active
            """, new
        {
            businessIds = businessIds.ToArray(), userId, owner = ProviderRoleNames.Owner,
            active = RoleAssignmentStatus.Active
        }, transaction, cancellationToken: ct))).ToHashSet();

    public async Task<IReadOnlyList<Guid>> OwnershipsEndedByClosureAsync(DbConnection connection,
        DbTransaction? transaction, Guid userId, CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT business_id FROM identity.role_assignments
            WHERE user_id = @userId AND role = @owner AND status = @revoked AND revoke_reason = @accountDeleted
            """, new
        {
            userId, owner = ProviderRoleNames.Owner, revoked = RoleAssignmentStatus.Revoked,
            accountDeleted = DeletionStatuses.AccountDeletedReason
        }, transaction, cancellationToken: ct))).ToList();

    public Task<bool> IsOwnerGrantPendingAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
        IReadOnlyCollection<Guid> claimantIds, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.users claimant
                           WHERE claimant.id = ANY(@claimantIds) AND claimant.status = @activeUser
                             AND NOT EXISTS (SELECT 1 FROM identity.role_assignments assignment
                                             WHERE assignment.user_id = claimant.id AND assignment.role = @owner
                                               AND assignment.business_id = @businessId))
            """, new
        {
            claimantIds = claimantIds.ToArray(), businessId, owner = ProviderRoleNames.Owner,
            activeUser = UserStatus.Active
        }, transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<Guid>> OwnersOfAsync(DbConnection connection, Guid businessId,
        CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT user_id FROM identity.role_assignments
            WHERE business_id = @businessId AND role = @owner AND status = @active ORDER BY user_id
            """, new { businessId, owner = ProviderRoleNames.Owner, active = RoleAssignmentStatus.Active },
            cancellationToken: ct))).ToList();

    public Task<bool> AnyWithoutOwnerAsync(DbConnection connection, DbTransaction? transaction,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM unnest(@businessIds) AS business(id)
                           WHERE NOT EXISTS (SELECT 1 FROM identity.role_assignments assignment
                                             WHERE assignment.business_id = business.id AND assignment.role = @owner
                                               AND assignment.status = @active))
            """, new
        {
            businessIds = businessIds.ToArray(),
            owner = ProviderRoleNames.Owner,
            active = RoleAssignmentStatus.Active
        }, transaction, cancellationToken: ct));

    public async Task<IReadOnlySet<Guid>> OwnedAmongAsync(DbConnection connection,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT business_id FROM identity.role_assignments
            WHERE business_id = ANY(@businessIds) AND role = @owner AND status = @active
            """, new
        {
            businessIds = businessIds.ToArray(),
            owner = ProviderRoleNames.Owner,
            active = RoleAssignmentStatus.Active
        }, cancellationToken: ct))).ToHashSet();

    public async Task<IReadOnlyList<ProviderRoleHolding>> HoldingsAsync(DbConnection connection,
        IReadOnlyCollection<Guid> userIds, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
        (await connection.QueryAsync<ProviderRoleHolding>(new CommandDefinition("""
            SELECT user_id AS userId, business_id AS businessId, role, branch_id AS branchId
            FROM identity.role_assignments
            WHERE user_id = ANY(@userIds) AND business_id = ANY(@businessIds) AND status = @active
            ORDER BY user_id, business_id, role, branch_id
            """, new
        {
            userIds = userIds.ToArray(),
            businessIds = businessIds.ToArray(),
            active = RoleAssignmentStatus.Active
        }, cancellationToken: ct))).ToList();

    public async Task<IReadOnlyList<ProviderRoleHolding>> BusinessesWithRolesAsync(DbConnection connection,
        DbTransaction? transaction, Guid userId, int limit, CancellationToken ct) =>
        (await connection.QueryAsync<ProviderRoleHolding>(new CommandDefinition("""
            SELECT user_id AS userId, business_id AS businessId, role, branch_id AS branchId
            FROM identity.role_assignments
            WHERE user_id = @userId AND business_id IS NOT NULL AND status = @active
            ORDER BY business_id, role, branch_id
            LIMIT @limit
            """, new { userId, active = RoleAssignmentStatus.Active, limit }, transaction,
            cancellationToken: ct))).ToList();
}
