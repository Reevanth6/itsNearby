using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Admin;
using ItsNearby.Modules.Analytics;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Engagement;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Support;
using ItsNearby.Modules.Trust;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using ItsNearby.Worker.PrivacyCanary;

// ST-091, ST-052: `staff-factor ...` and `staff-role ...` run one ops command and exit; their words aren't
// configuration, so they aren't passed on.
var isStaffFactorCommand = StaffFactorCli.IsCommand(args);
var isStaffRoleCommand = StaffRoleCli.IsCommand(args);
var isOpsCommand = isStaffFactorCommand || isStaffRoleCommand;
var builder = Host.CreateApplicationBuilder(isOpsCommand ? [] : args);
// ST-082: JSON logs outside Development and, once Telemetry:OtlpEndpoint is set, OTLP export.
builder.AddItsNearbyTelemetry(TelemetryHost.Worker);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
builder.Services.AddNpgsqlDataSource(connectionString);
// The ops commands (staff-factor, staff-role) open their own connections, as the API's services do.
builder.Services.AddSingleton<IDbConnectionFactory, NpgsqlConnectionFactory>();
builder.Services.AddSingleton<IIdGenerator, UuidV7Generator>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<JobScheduler>();
// ST-050: jobs that publish events (claim evidence retention) write them to the outbox.
builder.Services.AddSingleton<OutboxWriter>();

// ARC-04.5: each module's event consumers (IEventConsumer) are registered here with AddEventConsumer; the dispatcher
// queues one delivery job per consumer and event.
builder.Services.AddHostedService<OutboxDispatcher>();
// ST-030: the search indexer and its category reindex and rebuild jobs, on the search-index queue (DEC-018).
SearchModule.RegisterIndexing(builder.Services, builder.Configuration);
// ST-040 slice 2: the open-now and live-status filters' rows, refreshed daily from Provider's read contract (the
// worker registers only that read, no endpoints).
ProviderModule.RegisterBranchAvailability(builder.Services);
// ST-050: the hourly expiry of claims whose information request went unanswered (SM-02).
ProviderModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-060 slice 2: offers expire when their valid_until passes, and removed offers are purged daily (design §8,
// §23.4.1).
CatalogModule.RegisterJobs(builder.Services, builder.Configuration);
SearchModule.RegisterAvailability(builder.Services, builder.Configuration);
// ARC-04.8 hourly purge of the query interpretation samples (ST-032, 30 days).
SearchModule.RegisterRetention(builder.Services, builder.Configuration);
// ST-042: the daily count of the sitemap's category × locality pairs.
SearchModule.RegisterSitemap(builder.Services, builder.Configuration);
// ST-033: the hourly purge of search history older than 90 days (ARC-04.8), and a user's history on EVT-04.
EngagementModule.RegisterJobs(builder.Services, builder.Configuration);
SupportModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-071: the hourly purge of what reports keep of people, and the count of overdue cases.
TrustModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-041: the raw analytics events' months.
AnalyticsModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-090: the audit writer for jobs and consumers, and the audit log's months.
AdminModule.RegisterJobs(builder.Services, builder.Configuration);

// ST-050: storage and the malware scanner, for the media jobs (fakes are refused in Production, ARC-06.3).
builder.Services.AddItsNearbyAdapters(builder.Configuration, builder.Environment);
// ST-050: the scan of each upload and the hourly purge of uploads never completed (IMG-03, SM-07).
MediaModule.RegisterJobs(builder.Services, builder.Configuration);
// ARC-04.6 jobs. Identity carries out deletion and export requests (ST-015, DEC-008) and purges its security records.
IdentityModule.RegisterJobs(builder.Services, builder.Configuration);
// ST-115: what each module puts in the file a person downloads with everything we have about them.
PersonalDataParts.Register(builder.Services, builder.Configuration);
// ARC-04.8 hourly purge of the platform tables (ST-017).
PlatformJobs.Register(builder.Services, builder.Configuration);
// DEC-013: the daily check for the month's IP database, when the API uses DB-IP (LOC-01.7).
IpDatabaseRefreshJob.Register(builder.Services, builder.Configuration);
// ST-082 slice 3: the privacy canary, when PrivacyCanary:BaseUrl is configured (design §11).
PrivacyCanaryJob.Register(builder.Services, builder.Configuration);
// ST-051 slice 4c: the web profile refresh on BranchUpdated and ProviderVerified (DEC-046; design §22, §25).
WebRevalidation.Register(builder.Services, builder.Configuration, builder.Environment);
// ARC-04.7: one job runner per unit of each queue's concurrency (Jobs:Queues).
JobQueues.Read(builder.Configuration).AddRunners(builder.Services);
builder.Services.AddHostedService<RecurringJobScheduler>();
// ST-082 slice 2: the job runners' counters, and the database gauges, read only here (architect review A-4).
builder.Services.AddInstrumentsAtStart<JobMetrics>();
builder.Services.AddSingleton<IDatabaseGaugeSource, PlatformGauges>();
builder.Services.AddHostedService<DatabaseGaugeSampler>();

// ST-091: only the staff-factor command needs the pepper (it hashes enrolment codes).
if (isStaffFactorCommand) IdentityModule.RegisterStaffFactorCommands(builder.Services, builder.Configuration);
if (isStaffRoleCommand) builder.Services.AddSingleton<StaffRoleCommands>();
using var host = builder.Build();
if (isOpsCommand)
{
    // Ctrl+C cancels the command cleanly: its transaction rolls back and the row locks it waits on are let go.
    using var cancel = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancelKey = (_, keyPress) =>
    {
        keyPress.Cancel = true;
        cancel.Cancel();
    };
    Console.CancelKeyPress += onCancelKey;
    try
    {
        Environment.ExitCode = isStaffRoleCommand
            ? await StaffRoleCli.RunAsync(host.Services, args, Console.Out, cancel.Token)
            : await StaffFactorCli.RunAsync(host.Services, args, Console.Out, cancel.Token);
    }
    finally
    {
        // Off before the source is disposed, so a late Ctrl+C can't reach a disposed source.
        Console.CancelKeyPress -= onCancelKey;
    }
    return;
}
host.Run();
