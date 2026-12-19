using Dapper;
using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>Search indexing settings (worker appsettings.json, provisional).</summary>
public sealed class SearchIndexingOptions
{
    public const string Section = "Search:Indexing";

    /// <summary>
    /// Documents per category-reindex or rebuild job. Each job is one transaction, which holds its documents' locks
    /// until it commits (CS-45) and must finish well inside the 5-minute job lease (ARC-04.6, no renewal yet).
    /// </summary>
    public int BatchSize { get; set; } = 200;

    /// <summary>
    /// The most documents one event may change (<see cref="ISearchDocumentSource.DocumentsChangedByAsync"/>): its
    /// delivery rewrites them in one transaction, under the same limits as a batch job. Above it the delivery fails.
    /// A <c>ProviderVerified</c> changes every public branch of the business, so the API's
    /// <c>ShopLocation:MaxBranchesPerBusiness</c> (50) must stay under it (ST-051 design §20).
    /// </summary>
    public int MaxDocumentsPerEvent { get; set; } = 200;

    /// <summary>
    /// ST-060 design §23.4.2: a branch's offer reindex chain that hasn't run a batch for this long is taken to have
    /// died (its job dead-lettered), so the next request starts a new chain. Well above a chain's length (a
    /// 1,000-offer branch is 5 batches of seconds). A batch waiting on a long retry (the runner backs off up to
    /// 30 minutes) may see its chain replaced: its next attempt finds another generation and stops.
    /// </summary>
    public int BranchReindexStaleMinutes { get; set; } = 30;

    /// <summary>Fails at worker start, not on the first job.</summary>
    public void EnsureValid()
    {
        if (BatchSize < 1)
            throw new InvalidOperationException($"{Section}:BatchSize must be at least 1.");
        if (MaxDocumentsPerEvent < 1)
            throw new InvalidOperationException($"{Section}:MaxDocumentsPerEvent must be at least 1.");
        if (BranchReindexStaleMinutes < 1)
            throw new InvalidOperationException($"{Section}:BranchReindexStaleMinutes must be at least 1.");
    }
}

/// <summary>A category reindex batch: the documents in these categories after <see cref="AfterId"/>.</summary>
public sealed record CategoryReindexPayload(IReadOnlyList<Guid> CategoryIds, Guid AfterId);

/// <summary>
/// Rewrites the documents in changed categories (EVT-14: names and aliases are their B-weight text, 07 SD-5), one
/// batch per job, each committed on its own; the job queues the next batch.
/// </summary>
public sealed class CategoryReindexJob(SearchDocumentWriter writer, JobScheduler jobs, SearchIndexingOptions options)
    : IJobHandler
{
    public const string JobTypeName = "search.reindex-categories";

    public string JobType => JobTypeName;

    /// <summary>The first batch, queued by the indexer in the TaxonomyChanged delivery's transaction.</summary>
    public static NewJob FirstBatch(IReadOnlyList<Guid> categoryIds, Guid correlationId) =>
        new(JobTypeName, new CategoryReindexPayload(categoryIds, Guid.Empty), CorrelationId: correlationId,
            Queue: SearchIndexer.QueueName);

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var batch = job.PayloadAs<CategoryReindexPayload>();
        var transaction = new IndexingTransaction(job.Connection, job.Transaction);
        var documents = (await job.Connection.QueryAsync<(string DocKind, Guid Id)>(new CommandDefinition("""
            SELECT doc_kind, id FROM search.search_documents
            WHERE category_ids && @categoryIds AND id > @afterId
            ORDER BY id LIMIT @batchSize
            """, new
        {
            categoryIds = batch.CategoryIds.ToArray(),
            afterId = batch.AfterId,
            batchSize = options.BatchSize
        }, job.Transaction, cancellationToken: ct)))
            .Select(document => new SearchDocumentKey(document.DocKind, document.Id)).ToList();

        await writer.ReindexAsync(documents, eventId: null, transaction, ct);
        if (documents.Count == options.BatchSize)
            await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(JobTypeName,
                batch with { AfterId = documents[^1].Id }, CorrelationId: job.CorrelationId,
                Queue: SearchIndexer.QueueName), ct);
    }
}

/// <summary>A rebuild batch: the documents of one kind after <see cref="AfterId"/>.</summary>
public sealed record SearchRebuildPayload(string DocKind, Guid AfterId);

/// <summary>
/// ReindexAll (07 SD-7): rewrites every document of one kind from its source and deletes those the source no longer
/// has, one batch per job, each committed on its own; the job queues the next batch. Run it once a source is
/// deployed everywhere (a dispatcher in an older worker skipped the new consumer), after a change to how documents
/// are built, or to repair the index. An operator starts it (developer notes); there is no endpoint yet.
/// </summary>
public sealed class SearchRebuildJob(SearchDocumentWriter writer, JobScheduler jobs, SearchIndexingOptions options,
    ILogger<SearchRebuildJob> logger) : IJobHandler
{
    public const string JobTypeName = "search.rebuild";

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var batch = job.PayloadAs<SearchRebuildPayload>();
        var transaction = new IndexingTransaction(job.Connection, job.Transaction);
        var sourceIds = await writer.GetSourceFor(batch.DocKind)
            .ListIdsAsync(batch.AfterId, options.BatchSize, transaction, ct);
        var indexedIds = (await job.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT id FROM search.search_documents WHERE doc_kind = @DocKind AND id > @AfterId
            ORDER BY id LIMIT @batchSize
            """, new { batch.DocKind, batch.AfterId, batchSize = options.BatchSize }, job.Transaction,
            cancellationToken: ct))).ToList();

        var (batchIds, batchEnd) = IndexBatches.Cut(sourceIds, indexedIds, options.BatchSize);
        await writer.ReindexAsync(batchIds.Select(id => new SearchDocumentKey(batch.DocKind, id)), eventId: null,
            transaction, ct);

        if (batchEnd is null)
        {
            logger.LogInformation("Search rebuild of {DocKind} documents finished", batch.DocKind);
            return;
        }
        await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(JobTypeName,
            batch with { AfterId = batchEnd.Value }, CorrelationId: job.CorrelationId,
            Queue: SearchIndexer.QueueName), ct);
    }
}

/// <summary>
/// Cuts one batch of a rewrite that pages two id lists in uuid order: the source's ids and the indexed ones (the
/// rebuild, a branch's offer reindex).
/// </summary>
public static class IndexBatches
{
    /// <summary>
    /// This job's ids, and where the next batch starts (null when this is the last batch). Both lists are read up to
    /// a full page (<paramref name="batchSize"/>); past the end of a full page the other list may hold ids this batch
    /// hasn't seen, so the batch stops at the first full page's end. It also stops at <paramref name="batchSize"/>
    /// ids, which the two lists together can pass. Ids the source lacks are in the batch: the writer deletes them.
    /// </summary>
    public static (IReadOnlyList<Guid> Ids, Guid? End) Cut(IReadOnlyList<Guid> sourceIds,
        IReadOnlyList<Guid> indexedIds, int batchSize)
    {
        Guid?[] fullPageEnds = [FullPageEndOf(sourceIds, batchSize), FullPageEndOf(indexedIds, batchSize)];
        var batchEnd = fullPageEnds.OfType<Guid>().Order(UuidOrder.Instance).Select(id => (Guid?)id).FirstOrDefault();
        var batchIds = sourceIds.Union(indexedIds)
            .Where(id => batchEnd is null || UuidOrder.Instance.Compare(id, batchEnd.Value) <= 0)
            .Order(UuidOrder.Instance).ToList();
        if (batchIds.Count <= batchSize)
            return (batchIds, batchEnd);

        var firstIds = batchIds[..batchSize];
        return (firstIds, firstIds[^1]);
    }

    private static Guid? FullPageEndOf(IReadOnlyList<Guid> ids, int batchSize) =>
        ids.Count == batchSize ? ids[^1] : null;
}

/// <summary>
/// Orders uuids as Postgres does (byte by byte, as written), so a batch cut in memory matches the database's
/// <c>id &gt; @afterId</c>.
/// </summary>
public sealed class UuidOrder : IComparer<Guid>
{
    public static readonly UuidOrder Instance = new();

    private UuidOrder() { }

    public int Compare(Guid x, Guid y) =>
        x.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(y.ToByteArray(bigEndian: true));
}
