using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Media;

/// <summary>
/// Security review ST-050 S-11 (DPDP minimisation): a claim evidence file no claim holds is deleted once it is
/// UnheldEvidenceDays (30, DEC-036) old, and at once when its owner's account is closed (EVT-04). A file a claim
/// holds is left to the claim's retention (OD-11). One owner at a time, each in its own transaction: the owner's
/// claimant lock first (the lock attach takes), then the files, then which of them a claim holds; the rest are
/// marked deleted and a <see cref="MediaObjectDeletionJob"/> deletes each one's objects (no storage call under the
/// lock). They are also marked unswept, so the hourly sweep deletes them if that job gives up (BUG-078).
/// </summary>
public sealed class UnheldEvidence(IClaimEvidenceHolds holds, JobScheduler jobs)
{
    public async Task DeleteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid ownerUserId,
        DateTimeOffset createdBefore, Guid? correlationId, CancellationToken ct)
    {
        await holds.LockOwnerAsync(connection, transaction, ownerUserId, ct);
        var candidates = (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM media.media_assets
            WHERE owner_user_id = @ownerUserId AND purpose = 'CLAIM_EVIDENCE' AND deleted_at IS NULL
              AND created_at < @createdBefore
            ORDER BY id
            FOR UPDATE
            """, new { ownerUserId, createdBefore = createdBefore.UtcDateTime }, transaction, cancellationToken: ct)))
            .ToList();
        if (candidates.Count == 0) return;
        var held = await holds.FindHeldAsync(connection, transaction, candidates, ct);
        var unheld = candidates.Where(id => !held.Contains(id)).ToArray();
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET deleted_at = now(), upload_key_swept_at = NULL, updated_at = now(), version = version + 1
            WHERE id = ANY(@unheld)
            """, new { unheld }, transaction, cancellationToken: ct));
        foreach (var mediaAssetId in unheld)
            await jobs.EnqueueAsync(connection, transaction,
                new NewJob(MediaObjectDeletionJob.JobTypeName, new MediaObjectDeletionPayload(mediaAssetId),
                    DedupKey: $"{MediaObjectDeletionJob.JobTypeName}:{mediaAssetId}", CorrelationId: correlationId),
                ct);
    }
}

/// <summary>
/// The daily sweep (ARC-04.8): one <see cref="UnheldEvidenceOwnerJob"/> for every owner with an evidence file past
/// its age. It only enqueues, a page of owners at a time, so every owner is reached each day, however many of them
/// hold only files a claim holds, and no claimant lock is taken here.
/// </summary>
public sealed class UnheldEvidenceCleanup(JobScheduler jobs, IClock clock, MediaOptions options,
    int ownersPerPage = UnheldEvidenceCleanup.OwnersPerPage) : IJobHandler
{
    public const string JobTypeName = "media.unheld-evidence-cleanup";
    public const int OwnersPerPage = 500;

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var createdBefore = clock.UtcNow.AddDays(-options.UnheldEvidenceDays);
        var after = Guid.Empty;
        while (true)
        {
            var owners = (await job.Connection.QueryAsync<Guid>(new CommandDefinition("""
                SELECT DISTINCT owner_user_id FROM media.media_assets
                WHERE purpose = 'CLAIM_EVIDENCE' AND deleted_at IS NULL AND created_at < @createdBefore
                  AND owner_user_id > @after -- also leaves out files with no owner (NULL)
                ORDER BY owner_user_id LIMIT @ownersPerPage
                """, new { createdBefore = createdBefore.UtcDateTime, after, ownersPerPage },
                job.Transaction, cancellationToken: ct))).ToList();
            foreach (var owner in owners)
                await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(UnheldEvidenceOwnerJob.JobTypeName,
                    new UnheldEvidenceOwnerPayload(owner, createdBefore),
                    DedupKey: $"{UnheldEvidenceOwnerJob.JobTypeName}:{owner}", CorrelationId: job.CorrelationId), ct);
            if (owners.Count < ownersPerPage) return;
            after = owners[^1];
        }
    }
}

public sealed record UnheldEvidenceOwnerPayload(Guid OwnerUserId, DateTimeOffset CreatedBefore);

/// <summary>
/// One owner's unheld evidence files past their age, in the job's own short transaction (CS-45). Its dedup key has
/// no date on purpose: while yesterday's job for the owner is still queued or retrying, today's is skipped, so two
/// never overlap for one owner; the next sweep catches up a day later.
/// </summary>
public sealed class UnheldEvidenceOwnerJob(UnheldEvidence unheld) : IJobHandler
{
    public const string JobTypeName = "media.unheld-evidence-owner";

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var payload = job.PayloadAs<UnheldEvidenceOwnerPayload>();
        return unheld.DeleteAsync(job.Connection, job.Transaction, payload.OwnerUserId, payload.CreatedBefore,
            job.CorrelationId, ct);
    }
}

/// <summary>EVT-04 AccountClosed: every evidence file of the account that no claim holds goes now.</summary>
public sealed class ClosedAccountEvidence(UnheldEvidence unheld) : IEventConsumer
{
    public const string Name = "media.closed-account-evidence";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } =
        new HashSet<string>(StringComparer.Ordinal) { IdentityEvents.AccountClosed };

    public string Queue => Jobs.DefaultQueue;

    public Task HandleAsync(EventDelivery delivery, CancellationToken ct) =>
        unheld.DeleteAsync(delivery.Connection, delivery.Transaction, UserIdOf(delivery.Event),
            DateTimeOffset.MaxValue, delivery.Event.CorrelationId, ct);

    /// <summary>Refused at delivery, so a malformed event is retried and then dead-lettered, never skipped.</summary>
    private static Guid UserIdOf(IntegrationEvent closedEvent) =>
        JsonSerializer.Deserialize<AccountClosedPayload>(closedEvent.PayloadJson, PayloadJson)?.UserId
        ?? throw new InvalidOperationException($"Event {closedEvent.Id} names no userId.");
}
