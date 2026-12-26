using System.Data.Common;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider's answer to <see cref="ICatalogBranchAccess"/> (ST-060 design §10, §14; security review S-1, S-2, S-13):
/// <see cref="ProviderScope"/> over the branch row and its business row, on the caller's connection. The branch's
/// business comes from the branch row, and the roles are read for that business, so a role row naming a branch of
/// another business grants nothing.
/// </summary>
public sealed class CatalogBranchAccess(ProviderScope scope) : ICatalogBranchAccess
{
    public async Task<CatalogBranch?> CheckAsync(DbConnection connection, Guid caller, Guid branchId,
        string permission, CancellationToken ct)
    {
        var npgsql = (NpgsqlConnection)connection;
        var branch = await BranchRows.ReadAsync(npgsql, null, branchId, ct);
        if (branch is null) return null;
        var business = await ProviderScope.BusinessAsync(npgsql, null, branch.BusinessId, BusinessLock.None, ct);
        return await AnswerAsync(npgsql, null, new BranchAndBusiness(caller, branch, business), permission, ct);
    }

    /// <summary>
    /// The branch's business <c>FOR SHARE</c>, found through the branch row, then the branch <c>FOR NO KEY UPDATE</c>:
    /// the order of every Provider write (design §14, CS-45).
    /// </summary>
    public async Task<CatalogBranch?> LockAsync(DbConnection connection, DbTransaction transaction, Guid caller,
        Guid branchId, string permission, CancellationToken ct)
    {
        var npgsql = (NpgsqlConnection)connection;
        var locking = (NpgsqlTransaction)transaction;
        var business = await ProviderScope.BusinessOfBranchAsync(npgsql, locking, branchId, BusinessLock.ForShare, ct);
        var branch = await BranchRows.ReadAsync(npgsql, locking, branchId, ct);
        return branch is null
            ? null
            : await AnswerAsync(npgsql, locking, new BranchAndBusiness(caller, branch, business), permission, ct);
    }

    private sealed record BranchAndBusiness(Guid Caller, BranchRow Branch, ScopedBusiness? Business);

    private async Task<CatalogBranch?> AnswerAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        BranchAndBusiness found, string permission, CancellationToken ct)
    {
        if (found.Business is not { } business) return null;
        var answer = await scope.CheckAsync(connection, transaction,
            new ScopeCheck(found.Caller, business, found.Branch.Id, permission, found.Branch.Status), ct);
        return answer.IsAllowed
            ? new CatalogBranch(found.Branch.Id, business.Id, found.Branch.Status, found.Branch.LocationType,
                business.VerificationStatus, business.ManagementStatus, answer.IsDraftCreator,
                business.SuspendsWritesTo(found.Branch))
            {
                ManagementChangedAt = business.ManagementChangedAt is { } changedAt
                    ? new DateTimeOffset(DateTime.SpecifyKind(changedAt, DateTimeKind.Utc))
                    : null
            }
            : null;
    }
}
