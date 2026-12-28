using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Trust.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// Trust: reports of wrong information (RPT-01, RPT-02, ST-071). Reviews, replies and their moderation come with
/// ST-070.
/// </summary>
public sealed class TrustModule : IModule
{
    public string Schema => "trust";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(OptionsOf(configuration)).AddFieldEncryptor(configuration).AddGuestKeys(configuration)
            .AddSingleton<ReportTurns>().AddSingleton<ReportLimits>().AddSingleton<ReportIntake>()
            .AddSingleton<ShopReports>().AddSingleton<StaffReports>().AddSingleton<StaffReportActions>()
            .AddSingleton<IReportCases, ReportCases>().AddSingleton<ISeriousReports, SeriousReports>()
            .AddInstrumentsAtStart<ReportMetrics>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => ReportEndpoints.Map(app);

    /// <summary>The worker's part: what is kept goes when its time is over, and the overdue cases are
    /// counted.</summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(OptionsOf(configuration))
            .AddSingleton<IJobHandler, ReportRetentionJob>().AddSingleton(ReportRetentionJob.Schedule)
            .AddSingleton<IDatabaseGaugeSource, ReportsOverdueGauge>();
    }

    private static ReportOptions OptionsOf(IConfiguration configuration)
    {
        var options = new ReportOptions();
        configuration.GetSection(ReportOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }
}
