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
            .AddSingleton(AuditPepper.From(configuration.GetValue($"{PepperSection}:OtpPepper", "")!))
            .AddSingleton<IAuditActors, RequestAuditActors>();

    // Identity's section: Identity checks the pepper's strength at startup (SecretRules).
    private const string PepperSection = "Security";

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
