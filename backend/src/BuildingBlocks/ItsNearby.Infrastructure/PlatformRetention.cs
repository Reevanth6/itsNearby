using Dapper;
using ItsNearby.SharedKernel;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Retention of the platform tables ("Platform:Retention"). Idempotency keys go when they expire (API-03.2: 24 h).
/// Finished jobs have no period in 05 §4, so these are provisional: SUCCEEDED or CANCELLED jobs after 7 days, DEAD
/// jobs after 30 days, so operators can still replay them (ARC-04.9). Listed for ST-086.
/// </summary>
public sealed class PlatformRetentionOptions
{
    public const string Section = "Platform:Retention";

    public int FinishedJobDays { get; set; } = 7;
    public int DeadJobDays { get; set; } = 30;

    public void EnsureValid()
    {
        if (FinishedJobDays <= 0 || DeadJobDays <= 0)
            throw new InvalidOperationException(
                $"{Section}:FinishedJobDays and {Section}:DeadJobDays must be greater than 0.");
    }
}

/// <summary>ARC-04.8 hourly cleanup of the platform tables (ST-017).</summary>
public sealed class PlatformRetentionCleanup(IClock clock, PlatformRetentionOptions options) : IJobHandler
{
    public const string JobTypeName = "platform.retention-cleanup";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM platform.idempotency_keys WHERE expires_at <= @now;
            DELETE FROM platform.job_attempts a USING platform.jobs j
              WHERE a.job_id = j.id AND (
                (j.status IN ('SUCCEEDED','CANCELLED') AND j.updated_at < @finishedBefore)
                OR (j.status = 'DEAD' AND j.updated_at < @deadBefore));
            DELETE FROM platform.jobs
              WHERE (status IN ('SUCCEEDED','CANCELLED') AND updated_at < @finishedBefore)
                 OR (status = 'DEAD' AND updated_at < @deadBefore);
            """, new
        {
            now, finishedBefore = now.AddDays(-options.FinishedJobDays), deadBefore = now.AddDays(-options.DeadJobDays)
        }, job.Transaction, cancellationToken: ct));
    }
}
