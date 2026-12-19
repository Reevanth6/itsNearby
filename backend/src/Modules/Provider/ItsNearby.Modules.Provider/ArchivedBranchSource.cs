using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider's answer to <see cref="IArchivedBranchSource"/> (ST-060 design §23.4.1, S-7): an archived branch, or any
/// branch of an archived business (a draft archived by a claim link or an account deletion keeps its branches as they
/// were), dated by the earlier archive (<c>least</c> skips a null). The daily purge walks it by keyset, so it reads
/// each branch once a day; an index on the archive dates waits until archived branches are many (ADR-02).
/// </summary>
public sealed class ArchivedBranchSource : IArchivedBranchSource
{
    public async Task<IReadOnlyList<ArchivedBranch>> ListAsync(DbTransaction transaction,
        DateTimeOffset archivedBefore, Guid afterId, int limit, CancellationToken ct) =>
        // Npgsql reads timestamptz as a UTC DateTime.
        (await transaction.Connection!.QueryAsync<(Guid BranchId, DateTime ArchivedAt)>(new CommandDefinition("""
            SELECT branch.id AS branchId, least(branch.archived_at, business.archived_at) AS archivedAt
            FROM provider.branches branch
            JOIN provider.businesses business ON business.id = branch.business_id
            WHERE (branch.archived_at < @archivedBefore OR business.archived_at < @archivedBefore)
              AND branch.id > @afterId
            ORDER BY branch.id
            LIMIT @limit
            """, new { archivedBefore, afterId, limit }, transaction, cancellationToken: ct)))
        .Select(row => new ArchivedBranch(row.BranchId,
            new DateTimeOffset(DateTime.SpecifyKind(row.ArchivedAt, DateTimeKind.Utc), TimeSpan.Zero)))
        .ToList();
}
