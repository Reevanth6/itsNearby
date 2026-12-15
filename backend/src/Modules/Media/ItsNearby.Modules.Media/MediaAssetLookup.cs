using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Media.Contracts;

namespace ItsNearby.Modules.Media;

/// <summary>The Media module's answer to <see cref="IMediaAssetLookup"/>, from its own table.</summary>
public sealed class MediaAssetLookup : IMediaAssetLookup
{
    public Task<MediaAssetSummary?> FindOwnedAsync(DbConnection connection, DbTransaction transaction,
        Guid ownerUserId, Guid mediaId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<MediaAssetSummary>(new CommandDefinition("""
            SELECT id, purpose, mime_type AS mimeType, processing_status AS processingStatus,
                   geotag_band AS geotagBand, geotag_business_id AS geotagBusinessId
            FROM media.media_assets
            WHERE id = @mediaId AND owner_user_id = @ownerUserId AND deleted_at IS NULL
            """, new { mediaId, ownerUserId }, transaction, cancellationToken: ct));
}
