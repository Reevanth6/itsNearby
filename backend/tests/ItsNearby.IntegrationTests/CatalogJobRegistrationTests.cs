using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The worker's part of the Catalog module (ST-060 slice 2, design §8, §16, §23.6): the expiry and purge jobs, built
/// from the worker's own settings, and the settings that would break them stop the host starting (lesson "a startup
/// check reads the value, not only that the setting exists"), including a retention below the triggers' floors.
/// </summary>
public sealed class CatalogJobRegistrationTests
{
    [Fact]
    public void The_worker_s_shipped_settings_build_both_jobs_with_their_schedules()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SystemClock())
            .AddSingleton<IIdGenerator>(new UuidV7Generator()).AddSingleton<JobScheduler>()
            .AddSingleton<OutboxWriter>()
            // ProviderModule.RegisterJobs registers this in the worker; the rest of it needs the audit log.
            .AddSingleton<IArchivedBranchSource, ArchivedBranchSource>();

        CatalogModule.RegisterJobs(services, ShippedWorkerSettings());
        using var provider = services.BuildServiceProvider();

        var handlers = provider.GetServices<IJobHandler>().Select(handler => handler.JobType).ToHashSet();
        Assert.Contains(OfferExpiryJob.JobTypeName, handlers);
        Assert.Contains(OfferPurgeJob.JobTypeName, handlers);
        var schedules = provider.GetServices<RecurringJob>().ToDictionary(job => job.Type, job => job.Interval);
        Assert.Equal(TimeSpan.FromMinutes(5), schedules[OfferExpiryJob.JobTypeName]);
        Assert.Equal(TimeSpan.FromDays(1), schedules[OfferPurgeJob.JobTypeName]);
        var options = provider.GetRequiredService<CatalogJobOptions>();
        Assert.Equal((180, 365, 500, 500), (options.RemovedRetentionDays, options.HistoryRetentionDays,
            options.ExpiryBatchSize, options.PurgeBatchSize));
        // ARC-04.8: both schedules pass the worker's startup check against its job retention (7 days).
        RecurringJob.EnsureValid(provider.GetServices<RecurringJob>(), handlers, TimeSpan.FromDays(7));
        // The stuck job alert reads each schedule's period (ST-082): the worker refused to start in CI's local stack
        // when the expiry job's 5 minutes had no rule. The rule itself is checked by its own test below.
        _ = new JobMetrics(TestMeters.Factory, provider.GetServices<RecurringJob>());
    }

    [Fact]
    public void The_stuck_job_rule_reads_every_period_the_worker_accepts()
    {
        var rules = File.ReadAllText(Path.Combine(PostgresFixture.MigrationsDirectory, "..", "..", "observability",
            "alerting", "rules.yaml"));

        Assert.All(JobMetrics.AlertedPeriods, period => Assert.Contains($"period=\"{period}\"", rules));
    }

    [Fact]
    public void Settings_left_out_take_their_defaults()
    {
        var options = CatalogJobOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal((180, 365, 5, 500, 500), (options.RemovedRetentionDays, options.HistoryRetentionDays,
            options.ExpiryIntervalMinutes, options.ExpiryBatchSize, options.PurgeBatchSize));
    }

    [Theory]
    [InlineData("Catalog:RemovedRetentionDays", "30")] // C-10: the floor itself, a day too few
    [InlineData("Catalog:HistoryRetentionDays", "90")]
    [InlineData("Catalog:Expiry:IntervalMinutes", "0")]
    [InlineData("Catalog:Expiry:BatchSize", "-1")]
    [InlineData("Catalog:Purge:BatchSize", "many")]
    [InlineData("Catalog:Purge:BatchSize", "1.5")]
    public void A_setting_below_its_floor_or_not_a_whole_number_stops_the_host_starting(string key, string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>(key, value)]).Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => CatalogModule.RegisterJobs(new ServiceCollection(), configuration));

        Assert.Contains(key, error.Message);
    }

    [Fact]
    public void The_smallest_retentions_sit_a_day_above_the_floors_the_triggers_hold()
    {
        // Migration 0056's guard_offer_delete and guard_history_mutation hold 30 and 90 days as constants.
        var migration = File.ReadAllText(Path.Combine(MigrationsFolder(), "0056_catalog_offers.sql"));

        Assert.Contains($"interval '{CatalogJobOptions.RemovedFloorDays} days'", migration);
        Assert.Contains($"interval '{CatalogJobOptions.HistoryFloorDays} days'", migration);
        var smallest = CatalogJobOptions.From(new ConfigurationBuilder().AddInMemoryCollection(
        [
            new KeyValuePair<string, string?>("Catalog:RemovedRetentionDays", "31"),
            new KeyValuePair<string, string?>("Catalog:HistoryRetentionDays", "91")
        ]).Build());
        Assert.Equal((31, 91), (smallest.RemovedRetentionDays, smallest.HistoryRetentionDays));
    }

    private static IConfiguration ShippedWorkerSettings() => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(RepositoryRoot(), "backend", "src", "Host.Worker", "appsettings.json")).Build();

    private static string MigrationsFolder() => Path.Combine(RepositoryRoot(), "infra", "db", "migrations");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "infra", "db", "migrations")))
            directory = directory.Parent!;
        return directory.FullName;
    }
}
