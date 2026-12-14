using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// Admin and audit: verification/moderation consoles, append-only audit log (OPS-01, 03 §3.11). Other modules write
/// the audit log through <see cref="IAuditLog"/> (ST-090).
/// </summary>
public sealed class AdminModule : IModule
{
    public string Schema => "admin";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton<IAuditLog, AuditLog>().AddHttpContextAccessor()
            .AddSingleton(_ => AuditPepper.From(PepperKey, configuration.GetValue(PepperKey, "")!))
            .AddSingleton<IAuditActors, RequestAuditActors>();

    // Identity's pepper, so an audit row's ip_hash matches the session's; checked again where it is first used.
    private const string PepperKey = "Security:OtpPepper";

    public void MapEndpoints(IEndpointRouteBuilder app) { }

    /// <summary>The worker's part: the audit writer for jobs and consumers, and the audit log's months.</summary>
    public static void RegisterJobs(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton(OptionsOf(configuration)).AddSingleton<IAuditLog, AuditLog>()
            .AddSingleton<IJobHandler, AuditPartitionMaintenance>().AddSingleton(AuditPartitionMaintenance.Schedule);

    private static AdminOptions OptionsOf(IConfiguration configuration)
    {
        var options = new AdminOptions();
        configuration.GetSection(AdminOptions.Section).Bind(options);
        options.EnsureValid();
        return options;
    }
}
