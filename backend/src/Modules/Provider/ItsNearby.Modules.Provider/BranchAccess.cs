using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A write to one branch at the version the caller read (If-Match, API-01.3).</summary>
public sealed record BranchVersionedWrite(Guid Caller, Guid BranchId, int Version);

/// <summary>A branch and its business, locked for a write in that order (design §13, CS-45).</summary>
public sealed record LockedBranch(BranchRow Branch, ScopedBusiness Business)
{
    /// <summary>J04 (ST-081 design §4.1): staff suspended the branch or its business, so no provider writes.</summary>
    public bool IsSuspended => Business.SuspendsWritesTo(Branch);
}

/// <summary>
/// A write's locks: the version read, the business, how the business is held, and the permission needed.
/// </summary>
public sealed record BranchLockRequest(BranchVersionedWrite Write, Guid BusinessId, BusinessLock BusinessLock,
    string Permission)
{
    /// <summary>
    /// The business <c>FOR SHARE</c>, then the branch <c>FOR NO KEY UPDATE</c> (CS-45): sibling branches' writes run
    /// side by side, and a claim decision's update of the business waits.
    /// </summary>
    public static BranchLockRequest Shared(BranchVersionedWrite write, Guid businessId, string permission) =>
        new(write, businessId, BusinessLock.ForShare, permission);

    /// <summary>The same locks and check, without the version.</summary>
    public BranchLockTarget Target => new(Write.Caller, Write.BranchId, BusinessId, BusinessLock, Permission);
}

/// <summary>
/// The locks of a write that names no version (ST-053: special hours and live status, architect §10 q5): who, which
/// branch of which business, how the business is held, and the permission needed.
/// </summary>
public sealed record BranchLockTarget(Guid Caller, Guid BranchId, Guid BusinessId, BusinessLock BusinessLock,
    string Permission)
{
    /// <summary>
    /// True for a write the caller refuses itself when it must (the live status: a clear stays open, ST-081 design
    /// §4.1); otherwise the lock refuses a suspended branch or business.
    /// </summary>
    public bool AllowsSuspended { get; init; }

    /// <summary>
    /// The business <c>FOR SHARE</c>, then the branch <c>FOR NO KEY UPDATE</c> (CS-45), as every branch write.
    /// </summary>
    public static BranchLockTarget Shared(Guid caller, Guid branchId, Guid businessId, string permission) =>
        new(caller, branchId, businessId, BusinessLock.ForShare, permission);
}

/// <summary>
/// Who may edit a branch, checked twice (ST-051 design §13, security review ST-051 S-5): first on a short unlocked
/// read, before the body is checked or anything is called, so nobody else learns from a validation error that a
/// branch exists; then in the write's transaction on the locked rows, with the version. Anything not allowed is the
/// same 404 as a branch that doesn't exist (API-04.2).
/// </summary>
public sealed class BranchAccess(ProviderScope scope)
{
    public ProviderScope Scope => scope;

    /// <summary>
    /// The branch, unlocked, if the caller holds <paramref name="permission"/> on it (the endpoint's own, ST-053
    /// design §14); else null, the caller's 404.
    /// </summary>
    public async Task<BranchRow?> ReadAllowedAsync(NpgsqlConnection connection, Guid caller, Guid branchId,
        string permission, CancellationToken ct)
    {
        var branch = await BranchRows.ReadAsync(connection, null, branchId, ct);
        var business = branch is null
            ? null
            : await ProviderScope.BusinessAsync(connection, null, branch.BusinessId, BusinessLock.None, ct);
        return business is not null && await scope.AllowsAsync(connection, null,
            new ScopeCheck(caller, business, branchId, permission, branch!.Status), ct)
            ? branch
            : null;
    }

    /// <summary>
    /// The business as asked, then the branch <c>FOR NO KEY UPDATE</c>, always in that order (CS-45). Publishing
    /// holds the business <c>FOR NO KEY UPDATE</c> from the start, since it may publish the business too (design
    /// §16.2): taking <c>FOR SHARE</c> and upgrading later could deadlock two publishes of sibling branches.
    /// </summary>
    public async Task<Result<LockedBranch>> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        BranchLockRequest request, CancellationToken ct)
    {
        var locked = await LockAnyVersionAsync(connection, transaction, request.Target, ct);
        if (!locked.IsSuccess) return locked;
        return locked.Value.Branch.Version == request.Write.Version
            ? locked
            : Result<LockedBranch>.Fail(ProviderErrors.BranchVersionConflict);
    }

    /// <summary>
    /// The same locks, in the same order, and the same check on the locked rows, for a write that names no version:
    /// a 404 when the caller may not, then 422 while staff have the branch or its business suspended (J04), or
    /// nobody manages the business (D037).
    /// </summary>
    public async Task<Result<LockedBranch>> LockAnyVersionAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, BranchLockTarget target, CancellationToken ct)
    {
        var business = await ProviderScope.BusinessAsync(connection, transaction, target.BusinessId,
            target.BusinessLock, ct);
        var branch = await BranchRows.ReadAsync(connection, transaction, target.BranchId, ct);
        if (business is null || branch is null || !await scope.AllowsAsync(connection, transaction,
                new ScopeCheck(target.Caller, business, branch.Id, target.Permission, branch.Status), ct))
            return Result<LockedBranch>.Fail(ProviderErrors.BranchNotFound);
        var locked = new LockedBranch(branch, business);
        // The live status refuses for itself (AllowsSuspended).
        if (target.AllowsSuspended) return Result<LockedBranch>.Ok(locked);
        if (locked.IsSuspended) return Result<LockedBranch>.Fail(ProviderErrors.Suspended);
        // BUG-032 A-1: until its staff's roles end, nobody puts a phone number back on an ownerless listing.
        return business.ManagementStatus == ManagementStatuses.Unmanaged
            ? Result<LockedBranch>.Fail(ProviderErrors.Unmanaged)
            : Result<LockedBranch>.Ok(locked);
    }
}
