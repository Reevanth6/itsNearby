using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// A business a user created or claimed: <paramref name="ClaimStatus"/> is their latest claim's, or null.
/// </summary>
public sealed record UserBusinessTie(Guid BusinessId, bool IsCreator, bool IsVerified, string? ClaimStatus);

/// <summary>A business as a staff page names it.</summary>
public sealed record BusinessSummary(Guid Id, string Name, string OperationalStatus);

/// <summary>
/// Provider's answers for Identity's staff page of a person (ST-081 design §3; ARC-02.1), on the caller's connection
/// and transaction, so a change that holds its locks never waits for a second connection (CS-45).
/// </summary>
public interface IUserBusinesses
{
    /// <summary>
    /// Every business the user created or claimed, archived ones included: whoever once had a part in one still has
    /// it for a conflict of interest.
    /// </summary>
    Task<IReadOnlyList<UserBusinessTie>> TiesAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        CancellationToken ct);

    /// <summary>The businesses that exist, by name.</summary>
    Task<IReadOnlyList<BusinessSummary>> SummariesAsync(DbConnection connection, DbTransaction? transaction,
        IReadOnlyCollection<Guid> businessIds, CancellationToken ct);
}
