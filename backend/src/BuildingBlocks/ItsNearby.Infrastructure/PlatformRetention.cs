using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Retention of the platform tables ("Platform:Retention"). Idempotency keys go when they expire (API-03.2: 24 h).
/// Finished jobs have no period in 05 §4, so these are provisional and listed for ST-086: SUCCEEDED or CANCELLED jobs
/// after 7 days; DEAD jobs after 30 days, unless they have a dead letter nobody has replayed yet, so a failure nobody
/// has dealt with stays replayable (ARC-04.9). A DEAD job with no unreplayed dead letter (replayed, or none) goes.
/// </summary>
public sealed class PlatformRetentionOptions
{
    public const string Section = "Platform:Retention";

    public int FinishedJobDays { get; set; } = 7;
    public int DeadJobDays { get; set; } = 30;

    /// <summary>
    /// A recurring job must run at least as often as this, or a purged window's job could be created again.
    /// </summary>
    public TimeSpan ShortestJobRetention => TimeSpan.FromDays(Math.Min(FinishedJobDays, DeadJobDays));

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
        // The jobs and their attempts go in one statement (one snapshot; the foreign key is checked at its end).
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM platform.idempotency_keys WHERE expires_at <= @now;
            WITH purged AS (
              SELECT j.id FROM platform.jobs j
              WHERE (j.status IN ('SUCCEEDED','CANCELLED') AND j.updated_at < @finishedBefore)
                 OR (j.status = 'DEAD' AND j.updated_at < @deadBefore
                     AND NOT EXISTS (SELECT 1 FROM platform.dead_letters d
                                     WHERE d.source = 'JOB' AND d.source_id = j.id AND d.replayed_at IS NULL))),
            purged_attempts AS (
              DELETE FROM platform.job_attempts WHERE job_id IN (SELECT id FROM purged))
            DELETE FROM platform.jobs WHERE id IN (SELECT id FROM purged);
            """, new
        {
            now, finishedBefore = now.AddDays(-options.FinishedJobDays), deadBefore = now.AddDays(-options.DeadJobDays)
        }, job.Transaction, cancellationToken: ct));
    }
}

/// <summary>The worker's platform jobs (ARC-04.8): the hourly platform purge and its settings.</summary>
public static class PlatformJobs
{
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        var retention = new PlatformRetentionOptions();
        configuration.GetSection(PlatformRetentionOptions.Section).Bind(retention);
        retention.EnsureValid();
        services.AddSingleton(retention)
            .AddSingleton<IJobHandler, PlatformRetentionCleanup>().AddSingleton(PlatformRetentionCleanup.Schedule);
    }
}
