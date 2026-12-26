using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// Whose data a business holds, for the file a person downloads (ST-115 design §4; ARC-02.1): Provider's own part and
/// Catalog's offers ask the same question.
/// </summary>
public interface IPersonalBusinesses
{
    /// <summary>
    /// The businesses the person owns now, and the drafts only they could write: created by them, never verified and
    /// owned by nobody; archived ones too. Never one they once added that someone else has owned since (security review
    /// ST-115 S-4).
    /// </summary>
    Task<IReadOnlyList<Guid>> OwnAsync(DbConnection connection, DbTransaction transaction, Guid userId,
        CancellationToken ct);
}
