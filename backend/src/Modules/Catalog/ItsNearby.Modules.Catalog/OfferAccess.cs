using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Catalog;

/// <summary>Whether a locked write needs the business VERIFIED and MANAGED for a role holder (S-14).</summary>
public enum ManagementRule
{
    /// <summary>Create, patch, publish and confirm: role holders need a VERIFIED, MANAGED business.</summary>
    RequiresManaged,

    /// <summary>Pause and DELETE only take claims down: an orphaned listing's staff may still do them (S-14).</summary>
    AnyManagement
}

/// <summary>
/// The permission checks every offer call makes (ST-060 design §10, §14; security review S-1, S-13, S-14): first an
/// unlocked check on a short read, before the body or the version is looked at (architect lesson "on a resource id,
/// check permission before anything else answers"); then, in the write's transaction, the business <c>FOR SHARE</c>
/// and the branch <c>FOR NO KEY UPDATE</c> through Provider's contract, checked again on the locked rows.
/// </summary>
public sealed class OfferAccess(IDbConnectionFactory database, ICatalogBranchAccess access)
{
    /// <summary>The first check of a create, made by the endpoint before the Idempotency-Key is looked at.</summary>
    public async Task<bool> MayUseBranchAsync(Guid caller, Guid branchId, string permission, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await access.CheckAsync(connection, caller, branchId, permission, ct) is not null;
    }

    /// <summary>The offer's branch, from the offer's own row, if the caller holds the permission there (S-1).</summary>
    public async Task<CatalogBranch?> BranchOfOfferAsync(Guid caller, Guid offerId, string permission,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var ownership = await OfferRows.OwnershipAsync(connection, offerId, ct);
        return ownership is null ? null : await BranchOfAsync(connection, caller, ownership, permission, ct);
    }

    /// <summary>
    /// S-1: the branch and business come from the offer's row, and both must match what Provider says of the branch;
    /// an offer whose business is not its branch's answers as a missing one.
    /// </summary>
    public async Task<CatalogBranch?> BranchOfAsync(NpgsqlConnection connection, Guid caller,
        OfferOwnership ownership, string permission, CancellationToken ct)
    {
        var branch = await access.CheckAsync(connection, caller, ownership.BranchId, permission, ct);
        return branch?.BusinessId == ownership.BusinessId ? branch : null;
    }

    /// <summary>The unlocked check of a branch named by id (a list).</summary>
    public Task<CatalogBranch?> BranchAsync(NpgsqlConnection connection, Guid caller, Guid branchId,
        string permission, CancellationToken ct) => access.CheckAsync(connection, caller, branchId, permission, ct);

    /// <summary>
    /// The locked check (design §10, §14): still allowed, not suspended by staff whatever the rule (J04) and, under
    /// <see cref="ManagementRule.RequiresManaged"/>, a role holder's business VERIFIED and MANAGED (S-14). A draft's
    /// creator is governed by the creator rule (S-13).
    /// </summary>
    public async Task<Result<CatalogBranch>> LockAsync(OfferWrite write, Guid branchId, string permission,
        ManagementRule rule, CancellationToken ct)
    {
        var branch = await access.LockAsync(write.Connection, write.Transaction, write.Caller, branchId, permission,
            ct);
        if (branch is null) return Result<CatalogBranch>.Fail(CatalogErrors.NotFound);
        if (branch.IsSuspended) return Result<CatalogBranch>.Fail(CatalogErrors.SuspendedBusiness);
        return rule == ManagementRule.AnyManagement || branch.IsDraftCreator || IsVerifiedAndManaged(branch)
            ? Result<CatalogBranch>.Ok(branch)
            : Result<CatalogBranch>.Fail(CatalogErrors.Unmanaged);
    }

    private static bool IsVerifiedAndManaged(CatalogBranch branch) =>
        branch.BusinessVerificationStatus == BusinessStates.Verified
        && branch.BusinessManagementStatus == BusinessStates.Managed;
}
