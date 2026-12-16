using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// The business a branch belongs to, for another module's conflict-of-interest check (OPS-01; ST-080 grievances).
/// Reads on the caller's connection and transaction (CS-45). Null when the branch doesn't exist.
/// </summary>
public interface IBranchBusinesses
{
    Task<Guid?> BusinessOfAsync(DbConnection connection, DbTransaction? transaction, Guid branchId,
        CancellationToken ct);
}
