using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Media;

/// <summary>
/// ARC-04.8 hourly purge of uploads never completed (design §6): after UnfinishedUploadHours the object, if any, is
/// deleted and the asset marked FAILED and deleted. Deleting an object is idempotent, so a retried batch is safe.
/// At most BatchSize assets go per run, so the rows are locked for a few storage calls only (CS-45); the next hour
/// takes the rest.
/// </summary>
public sealed class UnfinishedUploadCleanup(IObjectStorage storage, IClock clock, MediaOptions options) : IJobHandler
{
    public const string JobTypeName = "media.unfinished-upload-cleanup";
    public const int BatchSize = 50;

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var expired = (await job.Connection.QueryAsync<ExpiredUpload>(new CommandDefinition("""
            SELECT id, original_object_key AS ObjectKey FROM media.media_assets
            WHERE processing_status = 'PENDING_UPLOAD' AND deleted_at IS NULL AND created_at < @before
            ORDER BY created_at LIMIT @batchSize
            FOR UPDATE SKIP LOCKED
            """, new { before = now.AddHours(-options.UnfinishedUploadHours).UtcDateTime, batchSize = BatchSize },
            job.Transaction, cancellationToken: ct))).ToList();
        foreach (var upload in expired) await storage.DeleteAsync(upload.ObjectKey, ct);

        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = 'FAILED', deleted_at = @now, updated_at = @now, version = version + 1
            WHERE id = ANY(@ids)
            """, new { ids = expired.Select(upload => upload.Id).ToArray(), now = now.UtcDateTime },
            job.Transaction, cancellationToken: ct));
    }

    private sealed record ExpiredUpload
    {
        public Guid Id { get; init; }
        public string ObjectKey { get; init; } = "";
    }
}
