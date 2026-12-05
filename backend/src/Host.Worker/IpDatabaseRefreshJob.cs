using ItsNearby.Adapters.DbIp;
using ItsNearby.Infrastructure;

namespace ItsNearby.Worker;

/// <summary>
/// 03 §1.7, DEC-013: keeps the DB-IP Lite file the API reads for LOC-01.7 current. Runs daily, so a month's file is
/// fetched within a day of DB-IP publishing it, and a failed download is retried by the job runner, then the next day.
/// Registered only when the API uses the real geolocator ("Adapters:IpGeolocator:Provider" = DbIp).
/// </summary>
public sealed class IpDatabaseRefreshJob(DbIpDatabaseRefresher refresher) : IJobHandler
{
    public const string JobTypeName = "adapters.ip-database-refresh";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    /// <summary>
    /// Kept between the download's deadline and the end of the job's lease, which the runner doesn't renew yet
    /// (ARC-04.6): a run past its lease could be leased again by another worker.
    /// </summary>
    private static readonly TimeSpan LeaseMargin = TimeSpan.FromMinutes(1);

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) => refresher.RefreshAsync(ct);

    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        if (configuration[$"{DbIpOptions.Section}:Provider"] != DbIpOptions.ProviderName) return;
        var options = DbIpOptions.From(configuration);
        EnsureTheDownloadFitsTheLease(options);
        services.AddSingleton(options);
        // The refresher's own deadline covers the whole download; this client adds none.
        services.AddHttpClient(DbIpDatabaseRefresher.HttpClientName,
            client => client.Timeout = Timeout.InfiniteTimeSpan);
        services.AddSingleton<DbIpDatabaseRefresher>();
        services.AddSingleton<IJobHandler, IpDatabaseRefreshJob>().AddSingleton(Schedule);
    }

    private static void EnsureTheDownloadFitsTheLease(DbIpOptions options)
    {
        var longestDownload = JobRunner.LeaseDuration - LeaseMargin;
        if (TimeSpan.FromSeconds(options.DownloadTimeoutSeconds) > longestDownload)
            throw new InvalidOperationException($"{DbIpOptions.Section}:{nameof(DbIpOptions.DownloadTimeoutSeconds)} " +
                $"must be at most {longestDownload.TotalSeconds} s, inside the job's lease (ARC-04.6).");
    }
}
