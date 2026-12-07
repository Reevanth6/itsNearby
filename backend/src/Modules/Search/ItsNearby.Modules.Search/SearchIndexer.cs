using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The Search module's outbox consumer (03 §2, ARC-04.5, DEC-018), on the search-index queue (ARC-04.7). An event
/// rewrites the documents its sources say it changed, in the delivery's transaction. <c>TaxonomyChanged</c> (EVT-14)
/// starts a category reindex instead: a category can hold more documents than one short transaction should write.
/// </summary>
public sealed class SearchIndexer(SearchDocumentWriter writer, JobScheduler jobs) : IEventConsumer
{
    public const string Name = "search-indexer";
    public const string QueueName = "search-index";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public string ConsumerName => Name;

    public IReadOnlySet<string> EventTypes { get; } = writer.Sources.SelectMany(source => source.EventTypes)
        .Append(TaxonomyEvents.TaxonomyChanged).ToHashSet();

    public string Queue => QueueName;

    public async Task HandleAsync(EventDelivery delivery, CancellationToken ct)
    {
        var changeEvent = delivery.Event;
        var transaction = new IndexingTransaction(delivery.Connection, delivery.Transaction);
        if (changeEvent.Type == TaxonomyEvents.TaxonomyChanged)
        {
            var categoryIds = (JsonSerializer.Deserialize<TaxonomyChangedPayload>(changeEvent.PayloadJson, PayloadJson)
                ?? throw new InvalidOperationException($"Event {changeEvent.Id} has no payload.")).CategoryIds;
            await jobs.EnqueueAsync(delivery.Connection, delivery.Transaction,
                CategoryReindexJob.FirstBatch(categoryIds, changeEvent.CorrelationId), ct);
            return;
        }

        var changedDocuments = new List<SearchDocumentKey>();
        foreach (var source in writer.Sources.Where(source => source.EventTypes.Contains(changeEvent.Type)))
            changedDocuments.AddRange(await source.DocumentsChangedByAsync(changeEvent, transaction, ct));
        await writer.ReindexAsync(changedDocuments, changeEvent.Id, transaction, ct);
    }
}
