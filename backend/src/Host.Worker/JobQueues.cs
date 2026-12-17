using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// ARC-04.7: the queues this worker runs and how many jobs of each it runs at once (<c>Jobs:Queues</c>, provisional
/// values in appsettings.json). Each unit of concurrency is one <see cref="JobRunner"/>; runners lease with
/// SKIP LOCKED, so they share a queue as worker replicas do.
/// </summary>
public sealed class JobQueues
{
    public const string Section = "Jobs:Queues";

    private JobQueues(IReadOnlyDictionary<string, int> concurrencyByQueue) => ConcurrencyByQueue = concurrencyByQueue;

    public IReadOnlyDictionary<string, int> ConcurrencyByQueue { get; }

    /// <summary>Reads and checks the section: the default queue is always run, and every queue at least once.</summary>
    public static JobQueues Read(IConfiguration configuration)
    {
        var concurrencyByQueue = configuration.GetSection(Section).Get<Dictionary<string, int>>() ?? [];
        if (!concurrencyByQueue.ContainsKey(Jobs.DefaultQueue))
            throw new InvalidOperationException($"{Section} must run the '{Jobs.DefaultQueue}' queue.");
        foreach (var (queue, concurrency) in concurrencyByQueue)
        {
            if (concurrency < 1)
                throw new InvalidOperationException($"{Section}:{queue} must be at least 1.");
        }
        return new JobQueues(concurrencyByQueue);
    }

    /// <summary>Adds one job runner per unit of each queue's concurrency.</summary>
    public void AddRunners(IServiceCollection services)
    {
        services.AddSingleton(this);
        foreach (var (queue, concurrency) in ConcurrencyByQueue)
        {
            for (var runner = 0; runner < concurrency; runner++)
                services.AddSingleton<IHostedService>(provider => new JobRunner(queue,
                    provider.GetRequiredService<NpgsqlDataSource>(), provider.GetServices<IJobHandler>(),
                    provider.GetRequiredService<IClock>(), provider.GetRequiredService<IIdGenerator>(),
                    provider.GetRequiredService<JobMetrics>(), provider.GetRequiredService<ILogger<JobRunner>>()));
        }
    }

    /// <summary>
    /// Checked when the outbox dispatcher starts: a consumer whose queue no runner serves would have its events
    /// wait forever.
    /// </summary>
    public void EnsureRunsQueuesOf(IEnumerable<IEventConsumer> consumers)
    {
        foreach (var consumer in consumers)
        {
            if (!ConcurrencyByQueue.ContainsKey(consumer.Queue))
                throw new InvalidOperationException(
                    $"Event consumer '{consumer.ConsumerName}' uses queue '{consumer.Queue}', " +
                    $"which {Section} doesn't run.");
        }
    }
}
