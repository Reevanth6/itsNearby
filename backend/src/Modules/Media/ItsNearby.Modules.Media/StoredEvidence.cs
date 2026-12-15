using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media.Contracts;

namespace ItsNearby.Modules.Media;

/// <summary>The Media module's answer to <see cref="IStoredEvidence"/>: its own row, then the stored object.</summary>
public sealed class StoredEvidence(IDbConnectionFactory database, IObjectStorage storage) : IStoredEvidence
{
    public async Task<StoredEvidenceFile?> OpenAsync(Guid mediaId, CancellationToken ct)
    {
        EvidenceAsset? asset;
        await using (var connection = await database.OpenAsync(ct))
        {
            asset = await connection.QuerySingleOrDefaultAsync<EvidenceAsset>(new CommandDefinition("""
                SELECT original_object_key AS objectKey, mime_type AS mimeType, size_bytes AS sizeBytes
                FROM media.media_assets
                WHERE id = @mediaId AND purpose = 'CLAIM_EVIDENCE' AND processing_status = 'READY'
                  AND deleted_at IS NULL
                """, new { mediaId }, cancellationToken: ct));
        }
        if (asset is not { } found) return null;
        // The row outlives its object for a moment while a deletion job runs (ST-050 slice 3).
        if (await storage.GetInfoAsync(found.ObjectKey, ct) is null) return null;
        var content = await storage.OpenReadAsync(found.ObjectKey, ct);
        return new StoredEvidenceFile(content, found.MimeType, found.SizeBytes);
    }

    private sealed record EvidenceAsset(string ObjectKey, string MimeType, long SizeBytes);
}
