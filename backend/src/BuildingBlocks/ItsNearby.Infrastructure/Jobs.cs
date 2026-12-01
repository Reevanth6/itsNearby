using System.Text.Json;
using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>
/// A background job as its handler receives it (ARC-04.6). The handler writes through <see cref="Connection"/> and
/// <see cref="Transaction"/>; the job runner commits them together with the job's SUCCEEDED status, so database work
/// happens exactly once. Work outside the database must be idempotent: a failed attempt is retried.
/// </summary>
public sealed record JobExecution(Guid Id, string Type, string Payload, int Attempt, Guid? CorrelationId,
    NpgsqlConnection Connection, NpgsqlTransaction Transaction)
{
    /// <summary>The payload as the scheduler serialised it. Never null: the scheduler only stores objects.</summary>
    public T PayloadAs<T>() => JsonSerializer.Deserialize<T>(Payload, Jobs.PayloadJson)!;
}

/// <summary>Runs one type of job (ARC-04.6). Handlers are registered in the worker.</summary>
public interface IJobHandler
{
    string JobType { get; }

    Task HandleAsync(JobExecution job, CancellationToken ct);
}

/// <summary>
/// A job to enqueue. RunAt defaults to now. A DedupKey keeps at most one active (queued or running) job per key
/// (ux_jobs_dedup_active). Every job goes to the default queue, the only one a runner serves today; a queue
/// parameter arrives with the second queue (ARC-04.7), so no job can be stranded in a queue nobody leases.
/// </summary>
public sealed record NewJob(string Type, object Payload, DateTimeOffset? RunAt = null, string? DedupKey = null,
    Guid? CorrelationId = null);

public static class Jobs
{
    /// <summary>
    /// ARC-04.7 queue for small jobs. Per-queue concurrency arrives with the first queue that needs it.
    /// </summary>
    public const string DefaultQueue = "default";

    internal static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);
}

/// <summary>
/// Enqueues jobs inside the caller's transaction, so a job exists only if the change that needs it committed
/// (ARC-04.1, ARC-04.6).
/// </summary>
public sealed class JobScheduler(IIdGenerator ids, IClock clock)
{
    public Task EnqueueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, NewJob job,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO platform.jobs (id, queue, type, payload, run_at, dedup_key, correlation_id)
            VALUES (@id, @queue, @Type, @payload::jsonb, @runAt, @DedupKey, @CorrelationId)
            ON CONFLICT (dedup_key) WHERE dedup_key IS NOT NULL AND status IN ('QUEUED','RUNNING') DO NOTHING
            """, new
        {
            id = ids.NewId(), queue = Jobs.DefaultQueue, job.Type,
            payload = JsonSerializer.Serialize(job.Payload, Jobs.PayloadJson),
            runAt = job.RunAt ?? clock.UtcNow, job.DedupKey, job.CorrelationId
        }, transaction, cancellationToken: ct));
}
