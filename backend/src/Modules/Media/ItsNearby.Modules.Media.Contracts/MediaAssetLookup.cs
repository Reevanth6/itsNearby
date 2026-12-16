using System.Data.Common;

namespace ItsNearby.Modules.Media.Contracts;

/// <summary>
/// An uploaded file as another module may see it: never its storage key or content. <c>GeotagBand</c> is the scan's
/// band for an image (ST-052 slice 4), measured against <c>GeotagBusinessId</c>; staff-only, never for its uploader.
/// </summary>
public sealed record MediaAssetSummary(Guid Id, string Purpose, string MimeType, string ProcessingStatus,
    string? GeotagBand, Guid? GeotagBusinessId);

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

/// <summary>A claim evidence file's bytes for a staff viewer; the caller disposes it.</summary>
public sealed class StoredEvidenceFile(Stream content, string mimeType, long sizeBytes) : IAsyncDisposable
{
    public Stream Content { get; } = content;
    public string MimeType { get; } = mimeType;
    public long SizeBytes { get; } = sizeBytes;

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

/// <summary>
/// Opens a scanned-clean claim evidence file for the staff evidence viewer (ST-052, security S-1): the bytes go
/// through the API, never a storage URL. Null when the file is missing, deleted, not claim evidence or not clean.
/// Call it with no transaction open: it reads storage.
/// </summary>
public interface IStoredEvidence
{
    Task<StoredEvidenceFile?> OpenAsync(Guid mediaId, CancellationToken ct);
}

/// <summary>
/// The business a file belongs to, for another module's conflict-of-interest check (OPS-01; ST-080 grievances).
/// Reads on the caller's connection and transaction (CS-45). Null when the file is missing or a user's own.
/// </summary>
public interface IMediaBusinesses
{
    Task<Guid?> OwnerBusinessOfAsync(DbConnection connection, DbTransaction? transaction, Guid mediaId,
        CancellationToken ct);
}
