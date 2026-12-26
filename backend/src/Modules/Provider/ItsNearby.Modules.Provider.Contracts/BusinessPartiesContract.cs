using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// OPS-01's conflict of interest, for another module's staff queue (ST-071): the businesses a staff member has a part
/// in. A role now or ever, having created it, or a claim on it in any status. On the caller's connection (CS-45).
/// </summary>
public interface IBusinessParties
{
    Task<IReadOnlySet<Guid>> BusinessesOfAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        CancellationToken ct);
}
