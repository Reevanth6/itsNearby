using System.Data.Common;

namespace ItsNearby.Modules.Media.Contracts;

/// <summary>An uploaded file as another module may see it: never its storage key or content.</summary>
public sealed record MediaAssetSummary(Guid Id, string Purpose, string MimeType, string ProcessingStatus);

/// <summary>
/// Reads a user's own uploaded file for another module (ARC-02.1), e.g. Provider attaching claim evidence (ST-050).
/// Null when the file is missing, deleted or someone else's. It reads on the caller's connection and transaction,
/// so a caller holding a lock never waits for a second pooled connection (CS-45).
/// </summary>
public interface IMediaAssetLookup
{
    Task<MediaAssetSummary?> FindOwnedAsync(DbConnection connection, DbTransaction transaction, Guid ownerUserId,
        Guid mediaId, CancellationToken ct);
}
