using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Media;

/// <summary>
/// OD-11: Provider purged claim evidence past its retention, so its files are deleted. Only the claimant's own
/// CLAIM_EVIDENCE files are marked deleted, in the delivery's transaction; the objects themselves are deleted by a job
/// (storage is an external call, ARC-04). They are also marked unswept, so the hourly sweep deletes them if that job
/// gives up (BUG-078). A redelivery finds them deleted and queues nothing.
/// </summary>
public sealed class EvidenceDeletion(JobScheduler jobs) : IEventConsumer
{
    public const string Name = "media.evidence-deletion";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { ProviderEvents.ClaimEvidencePurged };

    public string Queue => Jobs.DefaultQueue;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var purged = PayloadOf(delivery.Event);
        var deleted = await delivery.Connection.QueryAsync<Guid>(new CommandDefinition("""
            UPDATE media.media_assets
            SET deleted_at = now(), upload_key_swept_at = NULL, updated_at = now(), version = version + 1
            WHERE id = ANY(@mediaAssetIds) AND owner_user_id = @claimant AND purpose = 'CLAIM_EVIDENCE'
              AND deleted_at IS NULL
            RETURNING id
            """, new { mediaAssetIds = purged.MediaAssetIds.ToArray(), claimant = purged.ClaimantUserId },
            delivery.Transaction, cancellationToken: ct));
        foreach (var mediaAssetId in deleted.Order())
            await jobs.EnqueueAsync(delivery.Connection, delivery.Transaction,
                new NewJob(MediaObjectDeletionJob.JobTypeName, new MediaObjectDeletionPayload(mediaAssetId),
                    DedupKey: $"{MediaObjectDeletionJob.JobTypeName}:{mediaAssetId}",
                    CorrelationId: delivery.Event.CorrelationId), ct);
    }

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static ClaimEvidencePurgedPayload PayloadOf(IntegrationEvent purgeEvent) =>
        JsonSerializer.Deserialize<ClaimEvidencePurgedPayload>(purgeEvent.PayloadJson, PayloadJson) is
        { MediaAssetIds: not null } payload
            ? payload
            : throw new InvalidOperationException($"Event {purgeEvent.Id} names no files.");
}

public sealed record MediaObjectDeletionPayload(Guid MediaAssetId);

/// <summary>
/// Deletes what storage holds of a file marked deleted: the upload and the scan's copy, whichever the row names
/// (BUG-078). Deleting a missing object succeeds, so a retry is harmless.
/// </summary>
public sealed class MediaObjectDeletionJob(IObjectStorage storage) : IJobHandler
{
    public const string JobTypeName = "media.delete-object";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var mediaAssetId = job.PayloadAs<MediaObjectDeletionPayload>().MediaAssetId;
        var objectKey = await job.Connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT original_object_key FROM media.media_assets WHERE id = @mediaAssetId AND deleted_at IS NOT NULL
            """, new { mediaAssetId }, job.Transaction, cancellationToken: ct));
        if (objectKey is not null) await storage.DeleteFileAsync(objectKey, ct);
    }
}
