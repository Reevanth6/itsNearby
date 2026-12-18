using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A write to one branch at the version the caller read (If-Match, API-01.3).</summary>
public sealed record BranchVersionedWrite(Guid Caller, Guid BranchId, int Version);

/// <summary>A branch and its business, locked for a write in that order (design §13, CS-45).</summary>
public sealed record LockedBranch(BranchRow Branch, ScopedBusiness Business);

/// <summary>
/// A write's locks: the version read, the business, how the business is held, and the permission needed.
/// </summary>
public sealed record BranchLockRequest(BranchVersionedWrite Write, Guid BusinessId, BusinessLock BusinessLock,
    string Permission);

/// <summary>
/// Who may edit a branch, checked twice (ST-051 design §13, security review ST-051 S-5): first on a short unlocked
/// read, before the body is checked or anything is called, so nobody else learns from a validation error that a
/// branch exists; then in the write's transaction on the locked rows, with the version. Anything not allowed is the
/// same 404 as a branch that doesn't exist (API-04.2).
/// </summary>
public sealed class BranchAccess(ProviderScope scope)
{
    public ProviderScope Scope => scope;

    /// <summary>The branch, unlocked, if the caller may edit it; else null, the caller's 404.</summary>
    public async Task<BranchRow?> ReadAllowedAsync(NpgsqlConnection connection, Guid caller, Guid branchId,
        CancellationToken ct)
    {
        var branch = await BranchRows.ReadAsync(connection, null, branchId, ct);
        var business = branch is null
            ? null
            : await ProviderScope.BusinessAsync(connection, null, branch.BusinessId, BusinessLock.None, ct);
        return business is not null && await scope.AllowsAsync(connection, null,
            new ScopeCheck(caller, business, branchId, ProviderPermissions.BranchProfileEdit, branch!.Status), ct)
            ? branch
            : null;
    }

    /// <summary>
    /// The business <c>FOR SHARE</c>, then the branch <c>FOR NO KEY UPDATE</c> (CS-45): sibling branches' writes run
    /// side by side, and a claim decision's update of the business waits. 404 unless still allowed, 412 when stale.
    /// </summary>
    public Task<Result<LockedBranch>> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        BranchVersionedWrite write, Guid businessId, CancellationToken ct) =>
        LockAsync(connection, transaction,
            new BranchLockRequest(write, businessId, BusinessLock.ForShare, ProviderPermissions.BranchProfileEdit), ct);

    /// <summary>
    /// The business as asked, then the branch <c>FOR NO KEY UPDATE</c>, always in that order (CS-45). Publishing
    /// holds the business <c>FOR NO KEY UPDATE</c> from the start, since it may publish the business too (design
    /// §16.2): taking <c>FOR SHARE</c> and upgrading later could deadlock two publishes of sibling branches.
    /// </summary>
    public async Task<Result<LockedBranch>> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        BranchLockRequest request, CancellationToken ct)
    {
        var business = await ProviderScope.BusinessAsync(connection, transaction, request.BusinessId,
            request.BusinessLock, ct);
        var branch = await BranchRows.ReadAsync(connection, transaction, request.Write.BranchId, ct);
        if (business is null || branch is null || !await scope.AllowsAsync(connection, transaction,
                new ScopeCheck(request.Write.Caller, business, branch.Id, request.Permission, branch.Status), ct))
            return Result<LockedBranch>.Fail(ProviderErrors.BranchNotFound);
        return branch.Version == request.Write.Version
            ? Result<LockedBranch>.Ok(new LockedBranch(branch, business))
            : Result<LockedBranch>.Fail(ProviderErrors.BranchVersionConflict);
    }
}
