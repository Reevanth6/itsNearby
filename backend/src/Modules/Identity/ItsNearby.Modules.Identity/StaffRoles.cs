using System.Collections.Frozen;
using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Authorization;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// An admin endpoint's staff check (DEC-020, 03 §4.15): the caller holds one of <see cref="Roles"/> as an ACTIVE
/// <c>identity.role_assignments</c> row. Read on every request, so a revoked role loses access at once rather than when
/// the access token expires. The staff policy pairs it with <see cref="LiveSessionRequirement"/> and the consent gate.
/// </summary>
public sealed class StaffRoleRequirement(IReadOnlyList<string> roles) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Roles { get; } = roles;
}

public sealed class StaffRoleHandler(IDbConnectionFactory database) : AuthorizationHandler<StaffRoleRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        StaffRoleRequirement requirement)
    {
        if (Callers.Read(context.User) is not { } caller) return;
        var ct = CancellableAuthorization.Of(context.Resource);
        await using var connection = await database.OpenAsync(ct);
        var holdsRole = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM identity.role_assignments
                           WHERE user_id = @UserId AND status = @active AND role = ANY(@roles))
            """, new { caller.UserId, active = RoleAssignmentStatus.Active, roles = requirement.Roles.ToArray() },
            cancellationToken: ct));
        if (holdsRole) context.Succeed(requirement);
    }
}

/// <summary>identity.role_assignments.status values (03 §3.1).</summary>
public static class RoleAssignmentStatus
{
    public const string Active = "ACTIVE";
    public const string Revoked = "REVOKED";
}

/// <summary>
/// The business roles of 01 §1.4, granted with provider claims (ST-050). Only these give provider access (ARC-07.7);
/// the platform staff roles (<c>StaffAccess</c>) don't.
/// </summary>
public static class BusinessRoles
{
    public const string Owner = "OWNER";
    public const string BranchManager = "BRANCH_MANAGER";
    public const string CatalogEditor = "CATALOG_EDITOR";

    public static readonly FrozenSet<string> All =
        new[] { Owner, BranchManager, CatalogEditor }.ToFrozenSet(StringComparer.Ordinal);
}
