using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>ARC-04.7 (ST-030): the queues the worker runs, read from Jobs:Queues.</summary>
public sealed class JobQueuesTests
{
    [Fact]
    public void Each_queue_gets_one_runner_per_unit_of_its_concurrency()
    {
        var queues = Read(("default", "1"), ("search-index", "4"));
        using var dataSource = NpgsqlDataSource.Create("Host=localhost");
        var services = new ServiceCollection()
            .AddSingleton(dataSource)
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton(new JobMetrics(TestMeters.Factory, []))
            .AddSingleton<ILogger<JobRunner>>(NullLogger<JobRunner>.Instance);

        queues.AddRunners(services);
        using var provider = services.BuildServiceProvider();

        Assert.Equal(5, provider.GetServices<IHostedService>().OfType<JobRunner>().Count());
        Assert.Same(queues, provider.GetRequiredService<JobQueues>());
        Assert.Equal(new Dictionary<string, int> { ["default"] = 1, ["search-index"] = 4 }, queues.ConcurrencyByQueue);
    }

    [Fact]
    public void The_default_queue_must_be_run()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => Read(("search-index", "4")));

        Assert.Equal("Jobs:Queues must run the 'default' queue.", refusal.Message);
    }

    [Fact]
    public void A_queue_must_run_at_least_one_job_at_a_time()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => Read(("default", "1"), ("search-index", "0")));

        Assert.Equal("Jobs:Queues:search-index must be at least 1.", refusal.Message);
    }

    [Fact]
    public void A_missing_section_runs_nothing_and_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => JobQueues.Read(new ConfigurationBuilder().Build()));
    }

    [Fact]
    public void The_worker_settings_run_the_default_queue()
    {
        // The shipped appsettings.json: a worker started with it must pass its own check.
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"), optional: false)
            .Build();

        Assert.Contains(Jobs.DefaultQueue, JobQueues.Read(settings).ConcurrencyByQueue.Keys);
    }

    private static JobQueues Read(params (string Queue, string Concurrency)[] queues) =>
        JobQueues.Read(new ConfigurationBuilder()
            .AddInMemoryCollection(queues.Select(queue =>
                KeyValuePair.Create($"{JobQueues.Section}:{queue.Queue}", (string?)queue.Concurrency)))
            .Build());
}
