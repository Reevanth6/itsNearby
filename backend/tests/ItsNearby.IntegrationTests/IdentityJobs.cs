using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Identity's job handlers, registered as the worker registers them, with every module's part of a person's file.
/// </summary>
internal sealed class IdentityJobs : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    public IdentityJobs(AuthTestHost host)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IClock>(host.Clock).AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton<JobScheduler>().AddSingleton<OutboxWriter>().AddSingleton<IAuditLog, AuditLog>();
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        IdentityModule.RegisterJobs(services, configuration);
        PersonalDataParts.Register(services, configuration);
        _provider = services.BuildServiceProvider();
        ByType = _provider.GetServices<IJobHandler>().ToDictionary(handler => handler.JobType);
    }

    public Dictionary<string, IJobHandler> ByType { get; }

    /// <summary>What the processor builds a person's file with.</summary>
    public DataFileBuilder Files => _provider.GetRequiredService<DataFileBuilder>();

    public IJobHandler Processor => ByType[DeletionRequestProcessor.JobTypeName];

    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
