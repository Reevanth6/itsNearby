using System.Security.Cryptography;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;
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
/// only while the file is still UPLOADED. A clean JPEG or PNG is then measured and stripped (ST-052 slice 4, design
/// §19): the band of its GPS point against the named business's storefronts is kept, the point is not, and the
/// copy is replaced by the file without its metadata; an image that can't be walked to its end is BLOCKED.
/// </summary>
public sealed class MediaScanJob(IObjectStorage storage, IMalwareScanner scanner, IStorefrontPoints storefronts,
    MediaOptions options, IClock clock, ILogger<MediaScanJob> logger) : IJobHandler
{
    public const string JobTypeName = "media.scan";
    public const string ScannedPrefix = "scanned/";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var mediaId = job.PayloadAs<MediaScanPayload>().MediaId;
        var asset = await job.Connection.QuerySingleOrDefaultAsync<ScannedAsset>(new CommandDefinition("""
            SELECT original_object_key AS ObjectKey, mime_type AS MimeType, size_bytes AS SizeBytes,
                   content_sha256 AS Sha256, subject_business_id AS SubjectBusinessId
            FROM media.media_assets
            WHERE id = @mediaId AND processing_status = 'UPLOADED' AND deleted_at IS NULL
            """, new { mediaId }, job.Transaction, cancellationToken: ct));
        if (asset is null) return;

        var scannedKey = ScannedPrefix + asset.ObjectKey;
        var outcome = await CheckCopyAsync(asset, scannedKey, ct) is { } clean
            ? await FinishCleanAsync(job, asset, scannedKey, clean, ct)
            : ScanOutcome.Blocked(BlockReasons.DecodeFailed);
        if (outcome.BlockReason is not null)
        {
            await storage.DeleteAsync(scannedKey, ct);
            logger.LogWarning("Media {MediaId} blocked: {BlockReason}", mediaId, outcome.BlockReason);
        }
        await storage.DeleteAsync(asset.ObjectKey, ct);
        await RecordAsync(job, mediaId, asset, scannedKey, outcome, ct);
    }

    /// <summary>The checked copy's bytes, or null when it is missing or fails the size, type or hash checks.</summary>
    private async Task<byte[]?> CheckCopyAsync(ScannedAsset asset, string scannedKey, CancellationToken ct)
    {
        if (await storage.GetInfoAsync(asset.ObjectKey, ct) is null) return null;
        await storage.CopyAsync(asset.ObjectKey, scannedKey, ct);
        var content = await ReadAtMostAsync(scannedKey, asset.SizeBytes + 1, ct);
        if (content.Length != asset.SizeBytes || !FileSignatures.Matches(asset.MimeType, content)
            || asset.Sha256 is null || !SHA256.HashData(content).AsSpan().SequenceEqual(asset.Sha256))
            return null;
        return content;
    }

    /// <summary>
    /// A file that passed the checks: the malware scan, then for an image the geotag band and the metadata strip
    /// (design §19). The stripped bytes replace the scanned copy; the GPS point is not kept past this method.
    /// </summary>
    private async Task<ScanOutcome> FinishCleanAsync(JobExecution job, ScannedAsset asset, string scannedKey,
        byte[] content, CancellationToken ct)
    {
        using (var stream = new MemoryStream(content, writable: false))
        {
            switch (await scanner.ScanAsync(stream, ct))
            {
                case ScanVerdict.Infected: return ScanOutcome.Blocked(BlockReasons.MalwareDetected);
                case ScanVerdict.Error:
                    throw new InvalidOperationException("The malware scanner could not scan the file; retrying.");
            }
        }
        if (MetadataStripper.Strip(asset.MimeType, content) is not { } stripped)
            return ScanOutcome.Blocked(BlockReasons.DecodeFailed);
        var band = await BandOfAsync(job, asset, content, ct);
        if (!ReferenceEquals(stripped, content)) await storage.PutAsync(scannedKey, stripped, asset.MimeType, ct);
        return new ScanOutcome(null, stripped.Length, SHA256.HashData(stripped), band);
    }

    private async Task<string?> BandOfAsync(JobExecution job, ScannedAsset asset, byte[] content,
        CancellationToken ct)
    {
        if (!MetadataStripper.ImageTypes.Contains(asset.MimeType)) return null;
        if (asset.SubjectBusinessId is not { } businessId) return GeotagBandCodes.NotMeasured;
        var points = await storefronts.ForBusinessAsync(job.Connection, job.Transaction, businessId, ct);
        return GeotagBands.Of(ExifGps.Read(asset.MimeType, content), points, options);
    }

    /// <summary>
    /// READY pointing at the scanned copy, with the stripped file's size and hash (content_sha256 is no longer what
    /// the client sent, architect §20) and the band; or BLOCKED. Only while the file is still UPLOADED.
    /// </summary>
    private Task RecordAsync(JobExecution job, Guid mediaId, ScannedAsset asset, string scannedKey,
        ScanOutcome outcome, CancellationToken ct)
    {
        var isReady = outcome.BlockReason is null;
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = @status, block_reason = @blockReason, original_object_key = @objectKey,
                size_bytes = COALESCE(@sizeBytes, size_bytes), content_sha256 = COALESCE(@sha256, content_sha256),
                geotag_band = @geotagBand, geotag_business_id = @geotagBusinessId,
                updated_at = @now, version = version + 1
            WHERE id = @mediaId AND processing_status = 'UPLOADED'
            """, new
        {
            mediaId, blockReason = outcome.BlockReason, now = clock.UtcNow.UtcDateTime,
            objectKey = isReady ? scannedKey : asset.ObjectKey,
            status = isReady ? ProcessingStatuses.Ready : ProcessingStatuses.Blocked,
            sizeBytes = outcome.SizeBytes, sha256 = outcome.Sha256, geotagBand = outcome.GeotagBand,
            geotagBusinessId = outcome.GeotagBand is null ? null : asset.SubjectBusinessId
        }, job.Transaction, cancellationToken: ct));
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
        public Guid? SubjectBusinessId { get; init; }
    }

    /// <summary>What the scan found: a block reason, or the stored file's size, hash and geotag band.</summary>
    private sealed record ScanOutcome(string? BlockReason, long? SizeBytes, byte[]? Sha256, string? GeotagBand)
    {
        public static ScanOutcome Blocked(string blockReason) => new(blockReason, null, null, null);
    }
}
