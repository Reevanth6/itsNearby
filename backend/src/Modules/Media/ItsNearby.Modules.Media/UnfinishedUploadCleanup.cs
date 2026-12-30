using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Media;

/// <summary>
/// ARC-04.8 hourly purge of upload keys (design §6). An upload never completed goes after UnfinishedUploadHours: its
/// object, if any, is deleted and the asset marked FAILED and deleted. A scanned file's upload key is deleted once
/// more after its URL expired, since the uploader could PUT to it after the scan, and nothing else would ever scan or
/// delete that object. A deleted file is swept as well, both of its objects, that long after its deletion: a PUT or a
/// scan still running could store one after <see cref="MediaObjectDeletionJob"/> had run, and that job could have
/// given up while storage was down (BUG-078). Deleting an object is idempotent, so a retried batch is safe. At most
/// BatchSize assets of each kind go per run, so the rows are locked for a few storage calls only (CS-45); the next
/// hour takes the rest.
/// </summary>
public sealed class UnfinishedUploadCleanup(IObjectStorage storage, IClock clock, MediaOptions options) : IJobHandler
{
    public const string JobTypeName = "media.unfinished-upload-cleanup";
    public const int BatchSize = 50;

    /// <summary>
    /// The URL is signed just after its row commits, and storage's clock may differ from ours, so a key is swept only
    /// this long after the URL's nominal expiry: a PUT can't land after the sweep.
    /// </summary>
    public static readonly TimeSpan SweepMargin = TimeSpan.FromHours(1);

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await PurgeUnfinishedAsync(job, now, ct);
        await SweepAsync(job, now, ct);
    }

    private async Task PurgeUnfinishedAsync(JobExecution job, DateTimeOffset now, CancellationToken ct)
    {
        var expired = await LockBatchAsync(job, """
            SELECT id, original_object_key AS ObjectKey FROM media.media_assets
            WHERE processing_status = 'PENDING_UPLOAD' AND deleted_at IS NULL AND created_at < @before
            ORDER BY created_at LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, now.AddHours(-options.UnfinishedUploadHours), ct);
        foreach (var upload in expired) await storage.DeleteAsync(upload.ObjectKey, ct);
        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = 'FAILED', deleted_at = @now, upload_key_swept_at = @now, updated_at = @now,
                version = version + 1
            WHERE id = ANY(@ids)
            """, new { ids = expired.Select(upload => upload.Id).ToArray(), now = now.UtcDateTime },
            job.Transaction, cancellationToken: ct));
    }

    /// <summary>
    /// A scanned file loses its upload key once, and a deleted one both objects: its deletion marks it unswept again.
    /// Only the purge above marks its uploads swept itself: their URLs had long expired, and none was ever scanned.
    /// The conditions match ix_media_unswept (0089).
    /// </summary>
    private async Task SweepAsync(JobExecution job, DateTimeOffset now, CancellationToken ct)
    {
        var unswept = await LockBatchAsync(job, """
            SELECT id, original_object_key AS ObjectKey, deleted_at IS NOT NULL AS IsDeleted FROM media.media_assets
            WHERE upload_key_swept_at IS NULL AND created_at < @before
              AND (deleted_at < @before OR (deleted_at IS NULL AND processing_status IN ('READY','BLOCKED')))
            ORDER BY created_at LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, now.AddMinutes(-options.UploadUrlMinutes) - SweepMargin, ct);
        foreach (var asset in unswept)
        {
            if (asset.IsDeleted) await storage.DeleteFileAsync(asset.ObjectKey, ct);
            else await storage.DeleteAsync(StoredObjectKeys.UploadKeyOf(asset.ObjectKey), ct);
        }
        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets SET upload_key_swept_at = @now WHERE id = ANY(@ids)
            """, new { ids = unswept.Select(asset => asset.Id).ToArray(), now = now.UtcDateTime },
            job.Transaction, cancellationToken: ct));
    }

    private static async Task<List<AssetKey>> LockBatchAsync(JobExecution job, string sql, DateTimeOffset before,
        CancellationToken ct) =>
        (await job.Connection.QueryAsync<AssetKey>(new CommandDefinition(sql,
            new { before = before.UtcDateTime, batchSize = BatchSize }, job.Transaction, cancellationToken: ct)))
        .ToList();

    private sealed record AssetKey
    {
        public Guid Id { get; init; }
        public string ObjectKey { get; init; } = "";
        public bool IsDeleted { get; init; }
    }
}
