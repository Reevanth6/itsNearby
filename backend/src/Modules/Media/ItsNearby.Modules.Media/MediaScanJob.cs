using System.Security.Cryptography;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Media;

public sealed record MediaScanPayload(Guid MediaId);

/// <summary>
/// SM-07 scan of an uploaded file (IMG-03.1, NFR-08). The upload URL stays valid after complete, so the uploader could
/// still replace the object: the scan first copies it to a key no client was given a URL for (scanned/), then checks
/// only that copy, reading at most its declared size plus one byte. The copy must be the declared size, start with its
/// type's bytes and hash to the SHA-256 the uploader sent; then the malware scanner reads it. A clean file is READY and
/// points at the copy; anything else is BLOCKED with both objects deleted. A file missing from storage is BLOCKED too,
/// so a retry after a lost commit ends. A scanner error throws, and the job runner retries it. The row is not locked
/// while the file is read and scanned (CS-45): the dedup key keeps one scan per file, and the final update applies
/// only while the file is still UPLOADED.
/// </summary>
public sealed class MediaScanJob(IObjectStorage storage, IMalwareScanner scanner, IClock clock,
    ILogger<MediaScanJob> logger) : IJobHandler
{
    public const string JobTypeName = "media.scan";
    public const string ScannedPrefix = "scanned/";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var mediaId = job.PayloadAs<MediaScanPayload>().MediaId;
        var asset = await job.Connection.QuerySingleOrDefaultAsync<ScannedAsset>(new CommandDefinition("""
            SELECT original_object_key AS ObjectKey, mime_type AS MimeType, size_bytes AS SizeBytes,
                   content_sha256 AS Sha256
            FROM media.media_assets
            WHERE id = @mediaId AND processing_status = 'UPLOADED' AND deleted_at IS NULL
            """, new { mediaId }, job.Transaction, cancellationToken: ct));
        if (asset is null) return;

        var scannedKey = ScannedPrefix + asset.ObjectKey;
        var blockReason = await CheckCopyAsync(asset, scannedKey, ct);
        if (blockReason is not null)
        {
            await storage.DeleteAsync(scannedKey, ct);
            logger.LogWarning("Media {MediaId} blocked: {BlockReason}", mediaId, blockReason);
        }
        await storage.DeleteAsync(asset.ObjectKey, ct);

        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = @status, block_reason = @blockReason, original_object_key = @objectKey,
                updated_at = @now, version = version + 1
            WHERE id = @mediaId AND processing_status = 'UPLOADED'
            """, new
        {
            mediaId, blockReason, now = clock.UtcNow.UtcDateTime,
            objectKey = blockReason is null ? scannedKey : asset.ObjectKey,
            status = blockReason is null ? ProcessingStatuses.Ready : ProcessingStatuses.Blocked
        }, job.Transaction, cancellationToken: ct));
    }

    private async Task<string?> CheckCopyAsync(ScannedAsset asset, string scannedKey, CancellationToken ct)
    {
        if (await storage.GetInfoAsync(asset.ObjectKey, ct) is null) return BlockReasons.DecodeFailed;
        await storage.CopyAsync(asset.ObjectKey, scannedKey, ct);
        var content = await ReadAtMostAsync(scannedKey, asset.SizeBytes + 1, ct);
        if (content.Length != asset.SizeBytes || !FileSignatures.Matches(asset.MimeType, content)
            || asset.Sha256 is null || !SHA256.HashData(content).AsSpan().SequenceEqual(asset.Sha256))
            return BlockReasons.DecodeFailed;

        using var stream = new MemoryStream(content, writable: false);
        return await scanner.ScanAsync(stream, ct) switch
        {
            ScanVerdict.Clean => null,
            ScanVerdict.Infected => BlockReasons.MalwareDetected,
            _ => throw new InvalidOperationException("The malware scanner could not scan the file; retrying.")
        };
    }

    /// <summary>The object's bytes, stopping after maxBytes, so a replaced larger object can't fill memory.</summary>
    private async Task<byte[]> ReadAtMostAsync(string objectKey, long maxBytes, CancellationToken ct)
    {
        await using var stream = await storage.OpenReadAsync(objectKey, ct);
        var buffer = new byte[maxBytes];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), ct)) > 0)
            total += read;
        return buffer[..total];
    }

    private sealed record ScannedAsset
    {
        public string ObjectKey { get; init; } = "";
        public string MimeType { get; init; } = "";
        public long SizeBytes { get; init; }
        public byte[]? Sha256 { get; init; }
    }
}
