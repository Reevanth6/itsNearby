using ItsNearby.Infrastructure;
using ItsNearby.Modules.Analytics;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<JobScheduler>();

// ARC-04.5: each module's event consumers (IEventConsumer) are registered here with AddEventConsumer; the dispatcher
// queues one delivery job per consumer and event.
builder.Services.AddHostedService<OutboxDispatcher>();
// ST-030: the search indexer and its category reindex and rebuild jobs, on the search-index queue (DEC-018).
SearchModule.RegisterIndexing(builder.Services, builder.Configuration);
// ST-040 slice 2: the open-now and live-status filters' rows, refreshed daily from Provider's read contract (the
// worker registers only that read, no endpoints).
ProviderModule.RegisterBranchAvailability(builder.Services);
SearchModule.RegisterAvailability(builder.Services, builder.Configuration);
// ARC-04.8 hourly purge of the query interpretation samples (ST-032, 30 days).
SearchModule.RegisterRetention(builder.Services, builder.Configuration);
// ST-042: the daily count of the sitemap's category × locality pairs.
SearchModule.RegisterSitemap(builder.Services, builder.Configuration);
// ST-033: the hourly purge of search history older than 90 days (ARC-04.8), and a user's history on EVT-04.
EngagementModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-041: the raw analytics events' months.
AnalyticsModule.RegisterJobs(builder.Services, builder.Configuration);

// ARC-04.6 jobs. Identity carries out deletion and export requests (ST-015, DEC-008) and purges its security records.
IdentityModule.RegisterJobs(builder.Services, builder.Configuration);
// ARC-04.8 hourly purge of the platform tables (ST-017).
PlatformJobs.Register(builder.Services, builder.Configuration);
// DEC-013: the daily check for the month's IP database, when the API uses DB-IP (LOC-01.7).
IpDatabaseRefreshJob.Register(builder.Services, builder.Configuration);
// ARC-04.7: one job runner per unit of each queue's concurrency (Jobs:Queues).
JobQueues.Read(builder.Configuration).AddRunners(builder.Services);
builder.Services.AddHostedService<RecurringJobScheduler>();

builder.Build().Run();
