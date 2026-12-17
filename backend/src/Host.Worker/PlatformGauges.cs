using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// ARC-04.10's outbox and job gauges, by their ReqSec names, and whether JIT is on for the app's sessions (ADR-16,
/// from ST-084). Read by <see cref="DatabaseGaugeSampler"/>:
/// <list type="bullet">
/// <item>the unpublished events through <c>ix_outbox_unpublished</c> (partial on <c>published_at IS NULL</c>);</item>
/// <item>the due jobs of each queue through <c>ix_jobs_due</c> (<c>queue, run_at</c>, partial on QUEUED). A queue
/// this worker runs (<see cref="JobQueues"/>) and has nothing due reports 0; a job queued for later is not waiting
/// yet.</item>
/// </list>
/// </summary>
public sealed class PlatformGauges(JobQueues queues, ILogger<PlatformGauges> logger) : IDatabaseGaugeSource
{
    public const string OutboxPendingCount = "outbox_pending_count";
    public const string OutboxOldestPendingSeconds = "outbox_oldest_pending_seconds";
    public const string JobQueueDepth = "job_queue_depth";
    public const string JobOldestAgeSeconds = "job_oldest_age_seconds";
    public const string PostgresJitOn = "postgres_jit_on";
    public const string QueueTag = "queue";

    private bool _isJitOn;

    public string Name => "platform";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
    [
        new(OutboxPendingCount, "{event}", "Outbox events not yet published (ARC-04.10)."),
        new(OutboxOldestPendingSeconds, "s", "Age of the oldest unpublished outbox event; 0 when none (ARC-04.10)."),
        new(JobQueueDepth, "{job}", "Jobs due and waiting, by queue (ARC-04.10)."),
        new(JobOldestAgeSeconds, "s", "How long the oldest due job has waited, by queue; 0 when none (ARC-04.10)."),
        new(PostgresJitOn, "1", "1 when JIT is on for the app's database sessions, which ADR-16 turns off.")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition("""
            SELECT count(*)::float8 AS count,
                   coalesce(greatest(extract(epoch FROM @now - min(occurred_at)), 0), 0)::float8 AS oldestSeconds
            FROM platform.outbox_events WHERE published_at IS NULL;
            SELECT queue, count(*)::float8 AS count,
                   greatest(extract(epoch FROM @now - min(run_at)), 0)::float8 AS oldestSeconds
            FROM platform.jobs WHERE status = 'QUEUED' AND run_at <= @now GROUP BY queue;
            SELECT current_setting('jit') = 'on';
            """, new { now }, transaction, cancellationToken: ct));
        var outbox = await results.ReadSingleAsync<Backlog>();
        var dueByQueue = (await results.ReadAsync<QueueBacklog>()).ToDictionary(due => due.Queue);
        var isJitOn = await results.ReadSingleAsync<bool>();
        WarnWhenJitTurnsOn(isJitOn);

        var readings = new List<GaugeReading>
        {
            GaugeReading.Of(OutboxPendingCount, outbox.Count),
            GaugeReading.Of(OutboxOldestPendingSeconds, outbox.OldestSeconds),
            GaugeReading.Of(PostgresJitOn, isJitOn ? 1 : 0)
        };
        foreach (var queue in queues.ConcurrencyByQueue.Keys.Union(dueByQueue.Keys))
        {
            var due = dueByQueue.GetValueOrDefault(queue) ?? new QueueBacklog(queue, 0, 0);
            readings.Add(GaugeReading.Of(JobQueueDepth, due.Count, MetricTags.Of(QueueTag, queue)));
            readings.Add(GaugeReading.Of(JobOldestAgeSeconds, due.OldestSeconds, MetricTags.Of(QueueTag, queue)));
        }
        return readings;
    }

    /// <summary>
    /// ST-084: a worker started before migration 0020, a restore without the database's settings, or a 0020 that
    /// skipped its change leaves JIT on, which slows searches (ADR-16). Said once each time it turns on.
    /// </summary>
    private void WarnWhenJitTurnsOn(bool isJitOn)
    {
        if (isJitOn && !_isJitOn)
            logger.LogWarning("JIT is on for the app's database sessions; ADR-16 turns it off (migration 0020)");
        _isJitOn = isJitOn;
    }

    private sealed record Backlog(double Count, double OldestSeconds);

    private sealed record QueueBacklog(string Queue, double Count, double OldestSeconds);
}
