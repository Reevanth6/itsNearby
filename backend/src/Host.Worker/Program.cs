using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<JobScheduler>();

// TODO(R0, ST-030): register module event handlers (IIntegrationEventHandler) here, starting with the search indexer.
// Before the first handler, add per-consumer job fan-out (ARC-04.5) so one slow consumer cannot hold the batch.

builder.Services.AddHostedService<OutboxDispatcher>();

// ARC-04.6 jobs. Identity carries out deletion and export requests (ST-015, DEC-008) and purges its security records.
IdentityModule.RegisterJobs(builder.Services, builder.Configuration);
// ARC-04.8 hourly purge of the platform tables (ST-017).
var platformRetention = new PlatformRetentionOptions();
builder.Configuration.GetSection(PlatformRetentionOptions.Section).Bind(platformRetention);
platformRetention.EnsureValid();
builder.Services.AddSingleton(platformRetention)
    .AddSingleton<IJobHandler, PlatformRetentionCleanup>().AddSingleton(PlatformRetentionCleanup.Schedule);
builder.Services.AddHostedService<JobRunner>();
builder.Services.AddHostedService<RecurringJobScheduler>();

builder.Build().Run();
