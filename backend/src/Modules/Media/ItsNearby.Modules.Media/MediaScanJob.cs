using System.Security.Cryptography;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Media;

public sealed record MediaScanPayload(Guid MediaId);

/// <summary>
/// SM-07 scan of an uploaded file (IMG-03.1, NFR-08). The file must start with its type's bytes and hash to the
/// SHA-256 the uploader sent; then the malware scanner reads it. A clean file is READY; anything else is BLOCKED and
/// its object deleted, so nothing unscanned or infected stays in storage. A scanner error throws, and the job runner
/// retries it. Evidence is at most EvidenceMaxBytes (10 MB), so the file is read into memory once for all three
/// checks. The row is not locked while the file is read and scanned (CS-45): the dedup key keeps one scan per file,
/// and the final update applies only while the file is still UPLOADED.
/// </summary>
public sealed class MediaScanJob(IObjectStorage storage, IMalwareScanner scanner, IClock clock,
    ILogger<MediaScanJob> logger) : IJobHandler
{
    public const string JobTypeName = "media.scan";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var mediaId = job.PayloadAs<MediaScanPayload>().MediaId;
        var asset = await job.Connection.QuerySingleOrDefaultAsync<ScannedAsset>(new CommandDefinition("""
            SELECT original_object_key AS ObjectKey, mime_type AS MimeType, content_sha256 AS Sha256
            FROM media.media_assets
            WHERE id = @mediaId AND processing_status = 'UPLOADED' AND deleted_at IS NULL
            """, new { mediaId }, job.Transaction, cancellationToken: ct));
        if (asset is null) return;

        var content = await ReadAllAsync(asset.ObjectKey, ct);
        var blockReason = await BlockReasonOfAsync(asset, content, ct);
        if (blockReason is not null)
        {
            await storage.DeleteAsync(asset.ObjectKey, ct);
            logger.LogWarning("Media {MediaId} blocked: {BlockReason}", mediaId, blockReason);
        }

        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = @status, block_reason = @blockReason, updated_at = @now, version = version + 1
            WHERE id = @mediaId AND processing_status = 'UPLOADED'
            """, new
        {
            mediaId, blockReason, now = clock.UtcNow.UtcDateTime,
            status = blockReason is null ? ProcessingStatuses.Ready : ProcessingStatuses.Blocked
        }, job.Transaction, cancellationToken: ct));
    }

    private async Task<string?> BlockReasonOfAsync(ScannedAsset asset, byte[] content, CancellationToken ct)
    {
        if (!FileSignatures.Matches(asset.MimeType, content)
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

    private async Task<byte[]> ReadAllAsync(string objectKey, CancellationToken ct)
    {
        await using var stream = await storage.OpenReadAsync(objectKey, ct);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private sealed record ScannedAsset
    {
        public string ObjectKey { get; init; } = "";
        public string MimeType { get; init; } = "";
        public byte[]? Sha256 { get; init; }
    }
}
