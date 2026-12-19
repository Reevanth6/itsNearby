using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Search;

/// <summary>
/// One batch of a branch's offer reindex: the branch's OFFER documents after <see cref="AfterId"/>, in the pass
/// <see cref="Generation"/> started.
/// </summary>
public sealed record BranchOffersReindexPayload(Guid BranchId, long Generation, Guid AfterId);

/// <summary>
/// Starts a branch's offer reindex (ST-060 design §13.3, §23.4.2; S-5, A-6): a change to a branch that every one of
/// its offers' documents carries (its place, its status, its business's verification or operational status) is more
/// than one delivery should rewrite (a branch holds up to 1,000 offers), so it queues batched jobs instead. Requests
/// coalesce on <c>search.branch_offer_reindex</c>: a request raises the branch's requested generation, and queues a
/// first job only when no chain runs (or the running one has gone silent, <see
/// cref="SearchIndexingOptions.BranchReindexStaleMinutes"/>); a running chain starts one more pass at its end. So a
/// burst of edits makes at most one running chain and one pending pass a branch.
/// </summary>
public sealed class BranchOfferReindexRequests(JobScheduler jobs, SearchIndexingOptions options)
{
    /// <summary>
    /// Branch ids in order, so two requests for several branches lock their rows in one order (CS-45). A new chain
    /// starts exactly when the row is new, or had no chain, or its chain is stale: its running generation then becomes
    /// the requested one. Otherwise the running generation stays below the requested one, which the chain's last
    /// batch reads.
    /// </summary>
    private const string RequestSql = """
        INSERT INTO search.branch_offer_reindex AS reindex
          (branch_id, requested_generation, running_generation, running_since)
        SELECT branch_id, 1, 1, now() FROM unnest(@branchIds::uuid[]) AS ids(branch_id) ORDER BY branch_id
        ON CONFLICT (branch_id) DO UPDATE SET
          requested_generation = reindex.requested_generation + 1,
          running_generation = CASE
            WHEN reindex.running_generation IS NULL OR reindex.running_since < now() - @stale
              THEN reindex.requested_generation + 1
            ELSE reindex.running_generation END,
          running_since = CASE
            WHEN reindex.running_generation IS NULL OR reindex.running_since < now() - @stale THEN now()
            ELSE reindex.running_since END
        RETURNING branch_id AS branchId, running_generation AS runningGeneration,
                  running_generation = requested_generation AS isNewChain
        """;

    private const string OfferIdsSql = """
        SELECT id FROM search.search_documents WHERE branch_id = @branchId AND doc_kind = 'OFFER'
        """;

    private const string HideSql = """
        UPDATE search.search_documents SET is_searchable = false
        WHERE branch_id = @branchId AND doc_kind = 'OFFER' AND is_searchable
        """;

    /// <summary>
    /// Requests a reindex of these branches' offers in the caller's transaction (a delivery's): the generation rows
    /// are its first search locks (generation row → index state → availability → documents).
    /// </summary>
    public async Task RequestAsync(IReadOnlyCollection<Guid> branchIds, Guid correlationId,
        IndexingTransaction transaction, CancellationToken ct)
    {
        if (branchIds.Count == 0) return;
        var requests = await transaction.Connection.QueryAsync<(Guid BranchId, long RunningGeneration,
            bool IsNewChain)>(new CommandDefinition(RequestSql, new
            {
                branchIds = branchIds.Distinct().ToArray(),
                stale = TimeSpan.FromMinutes(options.BranchReindexStaleMinutes)
            }, transaction.Transaction, cancellationToken: ct));
        foreach (var request in requests.Where(request => request.IsNewChain))
            await jobs.EnqueueAsync(transaction.Connection, transaction.Transaction,
                BranchOffersReindexJob.BatchOf(new BranchOffersReindexPayload(request.BranchId,
                    request.RunningGeneration, Guid.Empty), correlationId), ct);
    }

    /// <summary>
    /// ST-060 design §23.4.4 (S-16, B-3): makes the branch's OFFER documents unsearchable until its reindex rewrites
    /// them, so none is matched or sorted at a place or in a status the branch no longer has. Called after
    /// <see cref="RequestAsync"/> in the same transaction, so in <see cref="IndexLocks"/>' order: the generation row,
    /// then the index state rows of the branch's document and its offers' documents in key order (the delivery's
    /// writer takes the branch's again, already held), then the branch's availability row, then the documents (at
    /// most the branch's 1,000 offers, through <c>ix_sd_branch</c>). A writer of one of these offers waits for its
    /// state row and then reads the source's current facts, so nothing written after this carries the old place.
    /// </summary>
    public async Task HideOffersAsync(Guid branchId, IndexingTransaction transaction, CancellationToken ct)
    {
        var offerIds = await transaction.Connection.QueryAsync<Guid>(new CommandDefinition(OfferIdsSql,
            new { branchId }, transaction.Transaction, cancellationToken: ct));
        var documents = offerIds.Select(id => new SearchDocumentKey(DocKinds.Offer, id)).ToList();
        if (documents.Count == 0) return;

        documents.Add(new SearchDocumentKey(DocKinds.Branch, branchId));
        await IndexLocks.LockIndexStatesAsync(documents, transaction, ct);
        await IndexLocks.LockBranchAvailabilityAsync([branchId], transaction, ct);
        await transaction.Connection.ExecuteAsync(new CommandDefinition(HideSql, new { branchId },
            transaction.Transaction, cancellationToken: ct));
    }
}

/// <summary>
/// <c>search.reindex-branch-offers</c> (ST-060 design §13.3, §23.4.2): rewrites one batch of a branch's OFFER
/// documents from the offer source, in the job's transaction, and queues the next. Each batch reads the source's ids
/// for the branch and the indexed ones, so a branch that stopped being public loses its offers' documents and one that
/// became public gains them. It first locks the branch's generation row: a batch of a chain that a stale-chain restart
/// replaced finds another generation and stops; the last batch starts one more pass if a request came in during this
/// one, else ends the chain. No dedup key: the generation row is what keeps one chain a branch.
/// </summary>
public sealed class BranchOffersReindexJob(SearchDocumentWriter writer, OfferDocumentSource source, JobScheduler jobs,
    SearchIndexingOptions options) : IJobHandler
{
    public const string JobTypeName = "search.reindex-branch-offers";

    private const string LockGenerationSql = """
        SELECT requested_generation AS requestedGeneration, running_generation AS runningGeneration
        FROM search.branch_offer_reindex WHERE branch_id = @BranchId FOR UPDATE
        """;

    // ix_sd_branch: at most a page of the branch's indexed offers, unsearchable ones included (design §3).
    private const string IndexedIdsSql = """
        SELECT id FROM search.search_documents
        WHERE branch_id = @BranchId AND doc_kind = 'OFFER' AND id > @AfterId ORDER BY id LIMIT @batchSize
        """;

    private const string NextPassSql = """
        UPDATE search.branch_offer_reindex SET running_generation = requested_generation, running_since = now()
        WHERE branch_id = @BranchId
        """;

    private const string EndChainSql = """
        UPDATE search.branch_offer_reindex SET running_generation = NULL, running_since = NULL
        WHERE branch_id = @BranchId
        """;

    private const string StillRunningSql = """
        UPDATE search.branch_offer_reindex SET running_since = now() WHERE branch_id = @BranchId
        """;

    public string JobType => JobTypeName;

    public static NewJob BatchOf(BranchOffersReindexPayload batch, Guid? correlationId) =>
        new(JobTypeName, batch, CorrelationId: correlationId, Queue: SearchIndexer.QueueName);

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var batch = job.PayloadAs<BranchOffersReindexPayload>();
        var generation = await job.Connection.QuerySingleOrDefaultAsync<GenerationRow>(new CommandDefinition(
            LockGenerationSql, batch, job.Transaction, cancellationToken: ct));
        if (generation?.RunningGeneration != batch.Generation) return;

        var transaction = new IndexingTransaction(job.Connection, job.Transaction);
        var sourceIds = await source.ListBranchIdsAsync(batch.BranchId, batch.AfterId, options.BatchSize,
            transaction, ct);
        var indexedIds = (await job.Connection.QueryAsync<Guid>(new CommandDefinition(IndexedIdsSql, new
        {
            batch.BranchId, batch.AfterId, batchSize = options.BatchSize
        }, job.Transaction, cancellationToken: ct))).ToList();
        var (batchIds, batchEnd) = IndexBatches.Cut(sourceIds, indexedIds, options.BatchSize);
        await writer.ReindexAsync(batchIds.Select(id => new SearchDocumentKey(DocKinds.Offer, id)), eventId: null,
            transaction, ct);

        if (batchEnd is { } end)
        {
            await ContinueAsync(job, StillRunningSql, batch with { AfterId = end }, ct);
            return;
        }
        if (generation.RequestedGeneration > batch.Generation)
        {
            await ContinueAsync(job, NextPassSql,
                batch with { Generation = generation.RequestedGeneration, AfterId = Guid.Empty }, ct);
            return;
        }
        await job.Connection.ExecuteAsync(new CommandDefinition(EndChainSql, batch, job.Transaction,
            cancellationToken: ct));
    }

    private async Task ContinueAsync(JobExecution job, string generationSql, BranchOffersReindexPayload next,
        CancellationToken ct)
    {
        await job.Connection.ExecuteAsync(new CommandDefinition(generationSql, next, job.Transaction,
            cancellationToken: ct));
        await jobs.EnqueueAsync(job.Connection, job.Transaction, BatchOf(next, job.CorrelationId), ct);
    }

    private sealed record GenerationRow(long RequestedGeneration, long? RunningGeneration);
}
