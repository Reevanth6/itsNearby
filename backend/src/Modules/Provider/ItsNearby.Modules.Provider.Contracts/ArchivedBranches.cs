using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// A branch that was archived, or whose business was, and since when: the earlier of the two archive dates.
/// </summary>
public sealed record ArchivedBranch(Guid BranchId, DateTimeOffset ArchivedAt);

/// <summary>
/// Archived branches for Catalog's purge (ST-060 design §23.4.1, security review S-7): their offers are removed on the
/// archive date's clock and purged with the other removed offers. A plain read in the caller's transaction, on its
/// connection (CS-45): it takes no lock, so the purge, which locks only offer rows, never waits on Provider.
/// </summary>
public interface IArchivedBranchSource
{
    /// <summary>
    /// Up to <paramref name="limit"/> branches whose own or whose business's archive is older than
    /// <paramref name="archivedBefore"/>, after <paramref name="afterId"/>, in Postgres uuid order.
    /// </summary>
    Task<IReadOnlyList<ArchivedBranch>> ListAsync(DbTransaction transaction,
        DateTimeOffset archivedBefore, Guid afterId, int limit, CancellationToken ct);
}
