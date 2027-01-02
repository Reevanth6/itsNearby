using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Support: grievances from users and guests (LEG-01, API-70.12, ST-080; DEC-047). Its own schema: grievances belong to
/// no product module, and the admin console reads them through the staff API (API-90.21). It also publishes who runs
/// the service, and <see cref="MapEndpoints"/> stops an API that would publish placeholders (BUG-098).
/// </summary>
public sealed class SupportModule : IModule
{
    public string Schema => "support";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        var company = new OperatorOptions();
        configuration.GetSection(OperatorOptions.Section).Bind(company);
        services.AddSingleton(company).AddSingleton(OptionsOf(configuration)).AddFieldEncryptor(configuration)
            .AddGuestKeys(configuration).AddSingleton<TicketNumbers>().AddSingleton<GrievanceLimits>()
            .AddSingleton<GrievanceIntake>().AddSingleton<GrievanceLookup>().AddSingleton<GrievanceConflicts>()
            .AddSingleton<StaffGrievanceQueue>().AddSingleton<GrievanceActionWriter>()
            .AddSingleton<StaffGrievanceActions>().AddSingleton<GrievanceContactReveal>()
            .AddInstrumentsAtStart<GrievanceMetrics>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // Here, as the environment is known by now, and the API alone publishes these: it stops before it serves.
        var services = app.ServiceProvider;
        PublishedDetails.EnsurePublishable(services.GetRequiredService<GrievanceOptions>(),
            services.GetRequiredService<OperatorOptions>(), services.GetRequiredService<IConfiguration>(),
            services.GetRequiredService<IHostEnvironment>());
        GrievanceEndpoints.Map(app);
        AdminGrievanceEndpoints.Map(app);
    }

    /// <summary>The worker's part: the retention job and the account-deletion purge (S-11, EVT-04).</summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(OptionsOf(configuration))
            .AddSingleton<IJobHandler, GrievanceRetentionJob>().AddSingleton(GrievanceRetentionJob.Schedule)
            .AddEventConsumer<GrievanceAccountPurge>().AddSingleton<IDatabaseGaugeSource, GrievanceSlaGauge>();
    }

    /// <summary>
    /// ST-115: the grievances of a person's file (<see cref="IPersonalDataPart"/>), for the worker's job.
    /// </summary>
    public static void RegisterPersonalData(IServiceCollection services, IConfiguration configuration) =>
        services.AddFieldEncryptor(configuration).AddSingleton<IPersonalDataPart, GrievancesDataPart>();

    private static GrievanceOptions OptionsOf(IConfiguration configuration)
    {
        var options = new GrievanceOptions();
        configuration.GetSection(GrievanceOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }
}
