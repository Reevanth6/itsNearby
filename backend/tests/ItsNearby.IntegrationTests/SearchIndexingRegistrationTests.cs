using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-030, ST-051 slice 4b: what the worker registers for search indexing and the availability rows, and the shipped
/// settings pass their checks.
/// </summary>
public sealed class SearchIndexingRegistrationTests
{
    [Fact]
    public void The_worker_gets_the_indexer_its_jobs_and_the_branch_and_offer_sources()
    {
        // DEC-018, design §17.2: the branch source's events reach the indexer beside the taxonomy's. ST-060 slice 3
        // (B follow-up "registrations"): the offer source, one instance, and the branch offer reindex job.
        var services = WorkerServices();

        SearchModule.RegisterIndexing(services, Settings(("Search:Indexing:BatchSize", "50"),
            ("Search:Indexing:MaxDocumentsPerEvent", "20"), ("Search:Indexing:BranchReindexStaleMinutes", "45"),
            ("Search:Coverage:SimplifyMetres", "750"), ("Search:Coverage:MetricSrid", "32644")));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        var indexer = Assert.IsType<SearchIndexer>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal(new HashSet<string>
        {
            ProviderEvents.BranchUpdated, ProviderEvents.ProviderVerified,
            ProviderEvents.BusinessOperationalStatusChanged, ProviderEvents.BusinessManagementChanged,
            TaxonomyEvents.TaxonomyChanged,
            CatalogEvents.OfferingChanged
        }, indexer.EventTypes);
        var sources = provider.GetServices<ISearchDocumentSource>().ToList();
        Assert.Equal([DocKinds.Branch, DocKinds.Offer], sources.Select(source => source.DocKind).Order());
        Assert.Same(provider.GetRequiredService<OfferDocumentSource>(),
            sources.Single(source => source.DocKind == DocKinds.Offer));
        Assert.Equal(["event.search-indexer", "search.rebuild", "search.reindex-branch-offers",
                "search.reindex-categories"],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
        var options = provider.GetRequiredService<SearchIndexingOptions>();
        Assert.Equal((50, 20, 45),
            (options.BatchSize, options.MaxDocumentsPerEvent, options.BranchReindexStaleMinutes));
        var coverage = provider.GetRequiredService<SearchCoverageOptions>();
        Assert.Equal((750, 32644), (coverage.SimplifyMetres, coverage.MetricSrid));
    }

    [Theory]
    [InlineData("SimplifyMetres", "499", "Search:Coverage:SimplifyMetres must be at least 500 (07 SD-3).")]
    [InlineData("MetricSrid", "0", "Search:Coverage:MetricSrid must be greater than 0.")]
    public void A_coverage_setting_that_could_leak_or_cant_work_is_refused_at_start(string setting, string value,
        string message)
    {
        // 07 SD-3, LOC-05.1: a finer generalisation would store a service area closer to what the owner drew.
        var refusal = Assert.Throws<InvalidOperationException>(() => SearchModule.RegisterIndexing(
            new ServiceCollection(), Settings(($"Search:Coverage:{setting}", value))));

        Assert.Equal(message, refusal.Message);
    }

    [Theory]
    [InlineData("BatchSize")]
    [InlineData("MaxDocumentsPerEvent")]
    [InlineData("BranchReindexStaleMinutes")]
    public void A_size_under_one_is_refused_at_start(string setting)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            SearchModule.RegisterIndexing(new ServiceCollection(), Settings(($"Search:Indexing:{setting}", "0"))));

        Assert.Equal($"Search:Indexing:{setting} must be at least 1.", refusal.Message);
    }

    [Fact]
    public void The_shipped_worker_settings_run_the_indexer_queue_four_at_a_time()
    {
        // ARC-04.7 search-index(4); the dispatcher refuses to start if a consumer's queue isn't run.
        var settings = ShippedSettings("worker-appsettings.json");
        var services = WorkerServices();
        SearchModule.RegisterIndexing(services, settings);
        ProviderModule.RegisterBranchAvailability(services);
        SearchModule.RegisterAvailability(services, settings);
        using var provider = services.BuildServiceProvider();
        var queues = JobQueues.Read(settings);

        queues.EnsureRunsQueuesOf(provider.GetServices<IEventConsumer>());

        Assert.Equal(4, queues.ConcurrencyByQueue[SearchIndexer.QueueName]);
        var options = provider.GetRequiredService<SearchIndexingOptions>();
        Assert.Equal((200, 200, 30), (options.BatchSize, options.MaxDocumentsPerEvent,
            options.BranchReindexStaleMinutes));
        var coverage = provider.GetRequiredService<SearchCoverageOptions>();
        Assert.Equal((500, 32643), (coverage.SimplifyMetres, coverage.MetricSrid));
    }

    [Fact]
    public void A_business_may_have_fewer_branches_than_one_event_may_reindex()
    {
        // Design §20, architect review of 5e94a65: a ProviderVerified delivery rewrites every public branch of the
        // business at once, and above the worker's limit it fails every retry. The two limits live in two hosts.
        var services = WorkerServices();
        SearchModule.RegisterIndexing(services, ShippedSettings("worker-appsettings.json"));
        using var provider = services.BuildServiceProvider();
        var maxDocumentsPerEvent = provider.GetRequiredService<SearchIndexingOptions>().MaxDocumentsPerEvent;

        var maxBranchesPerBusiness = ShopLocationOptions.From(ShippedSettings("api-appsettings.json"))
            .MaxBranchesPerBusiness;

        Assert.True(maxBranchesPerBusiness < maxDocumentsPerEvent,
            $"ShopLocation:MaxBranchesPerBusiness ({maxBranchesPerBusiness}) must stay under "
            + $"Search:Indexing:MaxDocumentsPerEvent ({maxDocumentsPerEvent}).");
    }

    [Fact]
    public void The_worker_gets_the_daily_availability_refresh_with_providers_read_and_nothing_else_of_it()
    {
        // ST-040 slice 2 (architect review §8): the worker resolves the refresh job's every dependency from Provider's
        // read contract alone, with no vocabulary and no endpoints, and schedules it daily. ST-051 slice 4b: a
        // changed branch's row is rewritten by a consumer on the search-index queue, beside the indexer.
        var services = WorkerServices();

        ProviderModule.RegisterBranchAvailability(services);
        SearchModule.RegisterAvailability(services, Settings(("Search:Availability:BatchSize", "50")));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        var consumer = Assert.IsType<BranchAvailabilityConsumer>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal(("search-availability", SearchIndexer.QueueName), (consumer.ConsumerName, consumer.Queue));
        Assert.Equal(new HashSet<string>
        {
            ProviderEvents.BranchUpdated, ProviderEvents.LiveStatusChanged,
            ProviderEvents.BusinessOperationalStatusChanged, ProviderEvents.BusinessManagementChanged
        }, consumer.EventTypes);
        Assert.Equal(["event.search-availability", "search.branch-availability-refresh"],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
        Assert.Equal((8, 50, 2), (provider.GetRequiredService<BranchAvailabilityOptions>().PeriodDays,
            provider.GetRequiredService<BranchAvailabilityOptions>().BatchSize,
            provider.GetRequiredService<BranchAvailabilityOptions>().WarnWithinDays));
        Assert.Null(provider.GetService<IBranchCardSource>());
    }

    [Theory]
    [InlineData("BatchSize", "0", "Search:Availability:BatchSize must be greater than 0.")]
    [InlineData("WarnWithinDays", "0", "Search:Availability:WarnWithinDays must be greater than 0.")]
    [InlineData("PeriodDays", "2", "Search:Availability:PeriodDays must be greater than WarnWithinDays.")]
    public void Availability_settings_that_cant_work_are_refused_at_start(string setting, string value,
        string message)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            SearchModule.RegisterAvailability(new ServiceCollection(),
                Settings(($"Search:Availability:{setting}", value))));

        Assert.Equal(message, refusal.Message);
    }

    private static IServiceCollection WorkerServices() => new ServiceCollection()
        .AddLogging()
        .AddSingleton<IIdGenerator, UuidV7Generator>()
        .AddSingleton<IClock, SystemClock>()
        .AddSingleton<JobScheduler>();

    private static IConfiguration ShippedSettings(string linkedFileName) => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, linkedFileName), optional: false)
        .Build();

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .Build();
}
