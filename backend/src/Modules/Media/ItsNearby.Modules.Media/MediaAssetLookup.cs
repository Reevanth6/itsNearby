using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media.Contracts;

namespace ItsNearby.Modules.Media;

/// <summary>The Media module's answer to <see cref="IMediaAssetLookup"/>, from its own table.</summary>
public sealed class MediaAssetLookup(IDbConnectionFactory database) : IMediaAssetLookup
{
    public async Task<MediaAssetSummary?> FindOwnedAsync(Guid ownerUserId, Guid mediaId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<MediaAssetSummary>(new CommandDefinition("""
            SELECT id, purpose, mime_type AS mimeType, processing_status AS processingStatus
            FROM media.media_assets
            WHERE id = @mediaId AND owner_user_id = @ownerUserId AND deleted_at IS NULL
            """, new { mediaId, ownerUserId }, cancellationToken: ct));
    }
}
