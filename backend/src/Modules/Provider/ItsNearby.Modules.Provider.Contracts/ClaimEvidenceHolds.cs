using System.Data.Common;

namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>
/// Which of a user's uploaded files a claim holds as evidence (ST-050, security review S-11), for Media's deletion
/// of files no claim holds. Call <see cref="LockOwnerAsync"/> first, in the caller's transaction: it takes the lock
/// that attaching evidence takes, so no claim attaches one of the files until that transaction ends.
/// </summary>
public interface IClaimEvidenceHolds
{
    Task LockOwnerAsync(DbConnection connection, DbTransaction transaction, Guid ownerUserId, CancellationToken ct);

    /// <summary>
    /// The files among <paramref name="mediaAssetIds"/> that any claim's evidence names, purged or not.
    /// </summary>
    Task<IReadOnlySet<Guid>> FindHeldAsync(DbConnection connection, DbTransaction transaction,
        IReadOnlyCollection<Guid> mediaAssetIds, CancellationToken ct);
}
