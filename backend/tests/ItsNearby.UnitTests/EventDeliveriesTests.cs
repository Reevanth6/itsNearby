using ItsNearby.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>ARC-04.5 (ST-030): how a module registers an event consumer in the worker.</summary>
public sealed class EventDeliveriesTests
{
    [Fact]
    public void A_registered_consumer_is_one_instance_with_a_delivery_job_of_its_own_type()
    {
        using var provider = new ServiceCollection().AddEventConsumer<IndexingConsumer>().BuildServiceProvider();

        var consumer = provider.GetRequiredService<IndexingConsumer>();
        var deliveryJob = Assert.Single(provider.GetServices<IJobHandler>());

        Assert.Same(consumer, Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal("event.indexing", deliveryJob.JobType);
        Assert.IsType<EventDeliveryJob>(deliveryJob);
    }

    [Fact]
    public void A_delivery_job_goes_on_the_consumer_queue_keyed_by_consumer_and_event()
    {
        var eventId = Guid.CreateVersion7();
        var correlationId = Guid.CreateVersion7();

        const string traceparent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

        var job = EventDeliveries.NewJobFor(new IndexingConsumer(), eventId, correlationId, traceparent);

        Assert.Equal(("event.indexing", "search-index", $"event.indexing:{eventId}", correlationId, traceparent),
            (job.Type, job.Queue, job.DedupKey, job.CorrelationId, job.Traceparent));
        Assert.Equal(new EventDeliveryPayload(eventId), job.Payload);
    }

    private sealed class IndexingConsumer : IEventConsumer
    {
        public string ConsumerName => "indexing";
        public IReadOnlySet<string> EventTypes { get; } = new HashSet<string> { "Test.Changed" };
        public string Queue => "search-index";

        public Task HandleAsync(EventDelivery delivery, CancellationToken ct) => Task.CompletedTask;
    }
}
