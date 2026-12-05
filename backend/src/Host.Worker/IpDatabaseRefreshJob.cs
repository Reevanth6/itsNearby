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

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) => refresher.RefreshAsync(ct);

    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        if (configuration[$"{DbIpOptions.Section}:Provider"] != DbIpOptions.ProviderName) return;
        var options = DbIpOptions.From(configuration);
        services.AddSingleton(options);
        services.AddHttpClient<DbIpDatabaseRefresher>(client =>
            client.Timeout = TimeSpan.FromSeconds(options.DownloadTimeoutSeconds));
        services.AddSingleton<IJobHandler, IpDatabaseRefreshJob>().AddSingleton(Schedule);
    }
}
