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

    public Task<bool> AnyWithoutOwnerAsync(DbConnection connection, IReadOnlyCollection<Guid> businessIds,
        CancellationToken ct) =>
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
        }, cancellationToken: ct));
}
