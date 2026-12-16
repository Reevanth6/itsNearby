using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider's answer to <see cref="IBranchBusinesses"/>, from its own table; deleted branches included.
/// </summary>
internal sealed class BranchBusinesses : IBranchBusinesses
{
    public Task<Guid?> BusinessOfAsync(DbConnection connection, DbTransaction? transaction, Guid branchId,
        CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            "SELECT business_id FROM provider.branches WHERE id = @branchId", new { branchId }, transaction,
            cancellationToken: ct));
}
