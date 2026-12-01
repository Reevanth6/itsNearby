using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// ARC-04.8 scheduled jobs: every 30 s, enqueues each recurring job for its current window (for example the hourly
/// retention purges). Every worker replica runs this; the dedup key (type + window) creates each window's job once,
/// and the job runner runs it like any other job. The schedules are checked when the worker starts
/// (<see cref="RecurringJob.EnsureValid"/>).
/// </summary>
public sealed class RecurringJobScheduler(NpgsqlDataSource dataSource, IEnumerable<RecurringJob> schedules,
    IEnumerable<IJobHandler> handlers, PlatformRetentionOptions retention, JobScheduler jobs, IClock clock,
    ILogger<RecurringJobScheduler> logger) : BackgroundService
{
    private readonly RecurringJob[] _schedules = ValidateSchedules(schedules, handlers, retention);

    /// <summary>How often each replica checks; windows are much longer, so a check every 30 s is plenty.</summary>
    internal TimeSpan CheckInterval { get; init; } = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await ScheduleSafelyAsync(stoppingToken);
            await WaitForNextCheckAsync(stoppingToken);
        }
    }

    /// <summary>
    /// Never throws: a database outage or a shutdown must not stop the worker. The next check retries.
    /// </summary>
    internal async Task ScheduleSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ScheduleDueAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Recurring job check cancelled");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Recurring job check failed");
        }
    }

    /// <summary>Enqueues every schedule's current window. Internal so integration tests can run one check.</summary>
    internal async Task ScheduleDueAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var now = clock.UtcNow;
        foreach (var schedule in _schedules)
            await jobs.EnqueueForWindowAsync(connection, transaction, schedule, schedule.GetWindowStart(now), ct);
        await transaction.CommitAsync(ct);
    }

    private static RecurringJob[] ValidateSchedules(IEnumerable<RecurringJob> schedules,
        IEnumerable<IJobHandler> handlers, PlatformRetentionOptions retention)
    {
        var checkedSchedules = schedules.ToArray();
        RecurringJob.EnsureValid(checkedSchedules, handlers.Select(handler => handler.JobType).ToHashSet(),
            retention.ShortestJobRetention);
        return checkedSchedules;
    }

    private async Task WaitForNextCheckAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(CheckInterval, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop condition ends the service.
        }
    }
}
