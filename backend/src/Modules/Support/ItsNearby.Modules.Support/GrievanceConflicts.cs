using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>What the conflict-of-interest rule reads of a ticket.</summary>
internal sealed record GrievanceParties(Guid? RaisedBy, string Category, string? TargetType, Guid? TargetId);

/// <summary>
/// OPS-01, J10, security S-9 (design §10): a staff member never handles a grievance
/// - they raised;
/// - about them (target USER);
/// - about a business, branch or file of a business they hold a role on.
///
/// An ACCOUNT or PRIVACY grievance about a staff member, or raised by one, is for a platform admin only (C-7): a
/// moderator never handles a peer's own complaint. Reviews are not built yet: a
/// REVIEW target is matched to its business when they are (the reviews story adds it here). Every read uses the
/// caller's connection and transaction (CS-45), and each answer reads the live role rows (S-4).
/// </summary>
internal sealed class GrievanceConflicts(IStaffQueries staff, IBranchBusinesses branches, IMediaBusinesses media)
{
    private static readonly string[] StaffRoles = [StaffAccess.Moderator, StaffAccess.PlatformAdmin];
    private static readonly string[] AdminRole = [StaffAccess.PlatformAdmin];

    /// <summary>Null when <paramref name="person"/> may handle the ticket; otherwise the 403 to give.</summary>
    public async Task<Error?> ProblemForAsync(SupportScope scope, GrievanceParties ticket, Guid person,
        CancellationToken ct)
    {
        if (ticket.RaisedBy == person) return StaffGrievanceErrors.ConflictOfInterest;
        if (ticket.TargetType == "USER" && ticket.TargetId.Equals(person))
            return StaffGrievanceErrors.ConflictOfInterest;
        if (await BusinessOfAsync(scope, ticket, ct) is { } businessId
            && await staff.HoldsBusinessRoleAsync(scope.Connection, scope.Transaction, person, businessId, ct))
            return StaffGrievanceErrors.ConflictOfInterest;
        return await IsAboutStaffAsync(scope, ticket, ct)
               && !await staff.HoldsRoleAsync(scope.Connection, scope.Transaction, person, AdminRole, ct)
            ? StaffGrievanceErrors.AdminOnly
            : null;
    }

    private Task<Guid?> BusinessOfAsync(SupportScope scope, GrievanceParties ticket, CancellationToken ct) =>
        (ticket.TargetType, ticket.TargetId) switch
        {
            ("BUSINESS", { } businessId) => Task.FromResult<Guid?>(businessId),
            ("BRANCH", { } branchId) => branches.BusinessOfAsync(scope.Connection, scope.Transaction, branchId, ct),
            ("MEDIA", { } mediaId) => media.OwnerBusinessOfAsync(scope.Connection, scope.Transaction, mediaId, ct),
            _ => Task.FromResult<Guid?>(null)
        };

    private async Task<bool> IsAboutStaffAsync(SupportScope scope, GrievanceParties ticket, CancellationToken ct)
    {
        if (ticket.Category is not ("ACCOUNT" or "PRIVACY")) return false;
        if (ticket is { TargetType: "USER", TargetId: { } userId } && await IsStaffAsync(scope, userId, ct))
            return true;
        return ticket.RaisedBy is { } raiser && await IsStaffAsync(scope, raiser, ct);
    }

    private Task<bool> IsStaffAsync(SupportScope scope, Guid userId, CancellationToken ct) =>
        staff.HoldsRoleAsync(scope.Connection, scope.Transaction, userId, StaffRoles, ct);
}
