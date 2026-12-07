using System.Text.Json;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The Search module's outbox consumer (03 §2, ARC-04.5, DEC-018), on the search-index queue (ARC-04.7). An event
/// rewrites the documents its sources say it changed, in the delivery's transaction, at most
/// <see cref="SearchIndexingOptions.MaxDocumentsPerEvent"/> of them. <c>TaxonomyChanged</c> (EVT-14) starts a
/// category reindex instead: a category can hold more documents than one short transaction should write.
/// </summary>
public sealed class SearchIndexer(SearchDocumentWriter writer, JobScheduler jobs, SearchIndexingOptions options)
    : IEventConsumer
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
        if (changeEvent.Type == TaxonomyEvents.TaxonomyChanged)
        {
            await jobs.EnqueueAsync(delivery.Connection, delivery.Transaction,
                CategoryReindexJob.FirstBatch(ReadChangedCategoryIds(changeEvent), changeEvent.CorrelationId), ct);
            return;
        }

        var transaction = new IndexingTransaction(delivery.Connection, delivery.Transaction);
        var changedDocuments = new HashSet<SearchDocumentKey>();
        foreach (var source in writer.Sources.Where(source => source.EventTypes.Contains(changeEvent.Type)))
            changedDocuments.UnionWith(await source.DocumentsChangedByAsync(changeEvent, transaction, ct));
        // CS-42/CS-45: a delivery holds its documents' locks until it commits, which must be soon and inside the
        // job lease; a source with a larger fan-out queues batched jobs instead.
        if (changedDocuments.Count > options.MaxDocumentsPerEvent)
            throw new InvalidOperationException(
                $"Event {changeEvent.Id} ({changeEvent.Type}) changes {changedDocuments.Count} search documents, " +
                $"more than {SearchIndexingOptions.Section}:MaxDocumentsPerEvent ({options.MaxDocumentsPerEvent}).");
        await writer.ReindexAsync(changedDocuments, changeEvent.Id, transaction, ct);
    }

    /// <summary>Refused at delivery, not later in a reindex job: a TaxonomyChanged must name its categories.</summary>
    private static IReadOnlyList<Guid> ReadChangedCategoryIds(IntegrationEvent changeEvent) =>
        JsonSerializer.Deserialize<TaxonomyChangedPayload>(changeEvent.PayloadJson, PayloadJson)?.CategoryIds
        ?? throw new InvalidOperationException($"Event {changeEvent.Id} names no categoryIds.");
}
