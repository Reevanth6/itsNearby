using System.Data.Common;

namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>A business role a user holds (03 §4.5): OWNER on every branch, or a role on one branch.</summary>
public sealed record ProviderRole(string Role, Guid? BranchId);

/// <summary>A business role someone holds (03 §4.5): who, on which business, and on which branch if one.</summary>
public sealed record ProviderRoleHolding(Guid UserId, Guid BusinessId, string Role, Guid? BranchId);

/// <summary>The business roles, as <c>identity.role_assignments</c> names them (03 §4.5).</summary>
public static class ProviderRoleNames
{
    public const string Owner = "OWNER";
    public const string BranchManager = "BRANCH_MANAGER";
    public const string CatalogEditor = "CATALOG_EDITOR";
}

/// <summary>
/// Identity's answers about business roles for the Provider module's permission check (ST-051 design §13, architect
/// review §11; ARC-02.1). Each reads on the caller's connection and transaction, so a write that has locked its row
/// sees the roles as they are at that moment (security review ST-051 S-5), and never waits for a second pooled
/// connection (CS-45).
/// </summary>
public interface IProviderRoles
{
    /// <summary>The user's ACTIVE roles on the business; empty when none.</summary>
    Task<IReadOnlyList<ProviderRole>> RolesOnAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        Guid businessId, CancellationToken ct);

    /// <summary>
    /// Whether the user holds an ACTIVE OWNER or BRANCH_MANAGER role on any business: someone who may set a shop's
    /// location somewhere (ST-051 design §14).
    /// </summary>
    Task<bool> HoldsLocationRoleAsync(DbConnection connection, Guid userId, CancellationToken ct);

    /// <summary>Whether anyone holds an ACTIVE OWNER role on the business; a draft's creator then has none.</summary>
    Task<bool> HasOwnerAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
        CancellationToken ct);

    /// <summary>
    /// Those of the businesses on which someone else holds an ACTIVE OWNER role too (ST-115: they stay with that person
    /// when this one closes their account).
    /// </summary>
    Task<IReadOnlySet<Guid>> OwnedByOthersAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct);

    /// <summary>The businesses the user's OWNER role ended on when their account closed (BUG-032).</summary>
    Task<IReadOnlyList<Guid>> OwnershipsEndedByClosureAsync(DbConnection connection, DbTransaction? transaction,
        Guid userId, CancellationToken ct);

    /// <summary>
    /// Whether one of these approved claimants is an ACTIVE account that never had an OWNER role on the business: the
    /// role is on its way (<c>ProviderVerified</c>), so the business isn't ownerless (BUG-032 design §3).
    /// </summary>
    Task<bool> IsOwnerGrantPendingAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
        IReadOnlyCollection<Guid> claimantIds, CancellationToken ct);

    /// <summary>Everyone holding an ACTIVE OWNER role on the business (ST-081: its staff page).</summary>
    Task<IReadOnlyList<Guid>> OwnersOfAsync(DbConnection connection, Guid businessId, CancellationToken ct);

    /// <summary>
    /// Whether any of the businesses has nobody holding an ACTIVE OWNER role, in one query (ST-051 design §14: a
    /// draft creator's look-up checks all their drafts at once), in the caller's transaction when it has one.
    /// </summary>
    Task<bool> AnyWithoutOwnerAsync(DbConnection connection, DbTransaction? transaction,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct);

    /// <summary>
    /// Those of the businesses on which someone holds an ACTIVE OWNER role, in one query (API-40.1, ST-053 slice b0a:
    /// a draft's creator lists only the drafts nobody owns, as <c>ProviderScope</c> decides; architect hook review).
    /// </summary>
    Task<IReadOnlySet<Guid>> OwnedAmongAsync(DbConnection connection, IReadOnlyCollection<Guid> businessIds,
        CancellationToken ct);

    /// <summary>
    /// The ACTIVE roles any of the users holds on any of the businesses, in one query (ST-051 slice 5: a staff list
    /// page shows the role each change's author holds now; security S-17). Empty when none.
    /// </summary>
    Task<IReadOnlyList<ProviderRoleHolding>> HoldingsAsync(DbConnection connection, IReadOnlyCollection<Guid> userIds,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct);

    /// <summary>
    /// The user's ACTIVE business roles on every business, at most <paramref name="limit"/> of them (API-40.1, ST-053
    /// design §17.2, architect §18 F5: the dashboard's business list). Ordered by business, then role.
    /// </summary>
    Task<IReadOnlyList<ProviderRoleHolding>> BusinessesWithRolesAsync(DbConnection connection,
        DbTransaction? transaction, Guid userId, int limit, CancellationToken ct);
}
