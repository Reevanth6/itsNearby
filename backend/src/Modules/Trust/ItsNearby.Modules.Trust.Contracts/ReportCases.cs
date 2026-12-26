using System.Data.Common;

namespace ItsNearby.Modules.Trust.Contracts;

/// <summary>
/// Whether a report case exists, for a grievance that links to one (DEC-048, API-90.21). On the caller's connection and
/// transaction (CS-45).
/// </summary>
public interface IReportCases
{
    Task<bool> ExistsAsync(DbConnection connection, DbTransaction? transaction, Guid caseId, CancellationToken ct);
}
