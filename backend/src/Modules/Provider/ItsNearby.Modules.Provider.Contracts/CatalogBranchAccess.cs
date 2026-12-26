using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// The 03 §4.5 permissions the provider APIs check (ST-051, ST-060). Here, in the contract, because Catalog names its
/// two to <see cref="ICatalogBranchAccess"/> (ST-060 design B-6): a code two modules match on lives once.
/// <c>catalog.import</c> waits for ST-201 (security review ST-060 S-2).
/// </summary>
public static class ProviderPermissions
{
    public const string BusinessProfileEdit = "business.profile.edit";
    public const string BranchProfileEdit = "branch.profile.edit";

    /// <summary>API-40.10, API-40.11: weekly and special hours (ST-053 design §14, security review S-1).</summary>
    public const string BranchHoursEdit = "branch.hours.edit";

    /// <summary>API-40.12: the live status (ST-053 design §14, security review ST-053 S-1).</summary>
    public const string BranchStatusSet = "branch.status.set";

    public const string CatalogOfferEdit = "catalog.offer.edit";
    public const string CatalogStockConfirm = "catalog.stock.confirm";
}

/// <summary>What more than one module tells a provider in the same words.</summary>
public static class ProviderRefusals
{
    /// <summary>J04 (ST-081 design §4.1): the same for every reason, which staff alone see (D-12).</summary>
    public const string Suspended = "This business is suspended. Contact support.";

    /// <summary>The error code of a write to a business nobody manages (ST-060 S-14, BUG-032).</summary>
    public const string UnmanagedCode = "business_unmanaged";
}

/// <summary>
/// A branch as an offer write needs it (ST-060 design §10): its ids from the branch row, never from the request
/// (S-1); its status; its business's verification and management; and whether the caller's access comes from a role
/// or from being the creator of a never-published draft nobody owns (S-13). Its location type, which never changes
/// (ST-051 design §13), says whether its address is public: a women-only room needs one that isn't (ST-114). Catalog
/// refuses a role holder's writes to a business that isn't VERIFIED and MANAGED (S-14); the creator's path is S-13's.
/// It refuses everyone's writes while <paramref name="IsSuspended"/>: staff suspended the branch or its business (J04,
/// ST-081 design §4.1).
/// </summary>
public sealed record CatalogBranch(
    Guid BranchId,
    Guid BusinessId,
    string BranchStatus,
    string LocationType,
    string BusinessVerificationStatus,
    string BusinessManagementStatus,
    bool IsDraftCreator,
    bool IsSuspended)
{
    /// <summary>
    /// When the business last lost its owner or was reclaimed (ST-060 S-9): a confirmation made by then doesn't count.
    /// </summary>
    public DateTimeOffset? ManagementChangedAt { get; init; }
}

/// <summary>
/// Provider's permission check for Catalog (ARC-02.1, ST-060 design §10, security review S-1). Each reads on the
/// caller's connection and transaction, so a write that holds its locks sees the roles as they are and never waits for
/// a second pooled connection (CS-45). A caller who may not act on the branch, an archived branch and a missing one
/// all answer null: the caller's 404 (API-04.2). The connection is Postgres's (Npgsql), the only store (ADR-03).
/// </summary>
public interface ICatalogBranchAccess
{
    /// <summary>The unlocked check, made first: before the body is validated or anything else is read.</summary>
    Task<CatalogBranch?> CheckAsync(DbConnection connection, Guid caller, Guid branchId, string permission,
        CancellationToken ct);

    /// <summary>
    /// The check in the write's transaction: the business <c>FOR SHARE</c>, then the branch <c>FOR NO KEY UPDATE</c>
    /// (design §14), then the roles.
    /// </summary>
    Task<CatalogBranch?> LockAsync(DbConnection connection, DbTransaction transaction, Guid caller, Guid branchId,
        string permission, CancellationToken ct);
}
