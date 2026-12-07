using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-030: what the worker registers for search indexing, and the shipped settings pass its checks.</summary>
public sealed class SearchIndexingRegistrationTests
{
    [Fact]
    public void The_worker_gets_the_indexer_and_its_category_reindex_and_rebuild_jobs()
    {
        var services = WorkerServices();

        SearchModule.RegisterIndexing(services, Settings(("Search:Indexing:BatchSize", "50")));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<SearchIndexer>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal(["event.search-indexer", "search.rebuild", "search.reindex-categories"],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
        Assert.Equal(50, provider.GetRequiredService<SearchIndexingOptions>().BatchSize);
    }

    [Fact]
    public void A_batch_size_under_one_is_refused_at_start()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            SearchModule.RegisterIndexing(new ServiceCollection(), Settings(("Search:Indexing:BatchSize", "0"))));

        Assert.Equal("Search:Indexing:BatchSize must be at least 1.", refusal.Message);
    }

    [Fact]
    public void The_shipped_worker_settings_run_the_indexer_queue_four_at_a_time()
    {
        // ARC-04.7 search-index(4); the dispatcher refuses to start if a consumer's queue isn't run.
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"), optional: false)
            .Build();
        var services = WorkerServices();
        SearchModule.RegisterIndexing(services, settings);
        using var provider = services.BuildServiceProvider();
        var queues = JobQueues.Read(settings);

        queues.EnsureRunsQueuesOf(provider.GetServices<IEventConsumer>());

        Assert.Equal(4, queues.ConcurrencyByQueue[SearchIndexer.QueueName]);
        Assert.Equal(200, provider.GetRequiredService<SearchIndexingOptions>().BatchSize);
    }

    private static IServiceCollection WorkerServices() => new ServiceCollection()
        .AddLogging()
        .AddSingleton<IIdGenerator, UuidV7Generator>()
        .AddSingleton<IClock, SystemClock>()
        .AddSingleton<JobScheduler>();

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .Build();
}
