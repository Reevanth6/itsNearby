using Dapper;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The locks every search writer takes, always in this order (CS-45; ST-060 design §23.4.2): a branch's offer reindex
/// row (<see cref="BranchOfferReindexRequests"/>), then the documents' index state rows in key order, then their
/// branches' availability rows in branch order, then the documents themselves.
/// </summary>
internal static class IndexLocks
{
    /// <summary>
    /// Shares the lock on the branches' <c>search.branch_availability</c> rows, inserting a placeholder for a branch
    /// without one, in branch id order (ST-040 slice 2, design §12). The availability writer locks them for update
    /// before it writes their documents, so the values the upsert copies from them can't change before this
    /// transaction ends, and a branch's first availability write either waits for these documents or comes first.
    /// A placeholder is written for any branch of the batch, public or not: one of a branch that isn't public has no
    /// pattern, so its documents fail closed, and the next daily refresh deletes it.
    /// </summary>
    public static Task LockBranchAvailabilityAsync(IEnumerable<Guid> branchIds, IndexingTransaction transaction,
        CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, computed_at)
            SELECT branch_id, '{}', now(), now() - interval '1 millisecond'
            FROM unnest(@branchIds::uuid[]) AS ids(branch_id) ORDER BY branch_id
            ON CONFLICT (branch_id) DO NOTHING;

            SELECT branch_id FROM search.branch_availability WHERE branch_id = ANY(@branchIds::uuid[])
            ORDER BY branch_id FOR SHARE;
            """, new { branchIds = branchIds.Distinct().ToArray() }, transaction.Transaction, cancellationToken: ct));

    /// <summary>
    /// Inserts missing state rows and locks existing ones, in key order so concurrent writers can't deadlock (CS-45).
    /// A row inserted here is locked too: another inserter of the key waits for this transaction.
    /// </summary>
    public static Task LockIndexStatesAsync(IReadOnlyCollection<SearchDocumentKey> documents,
        IndexingTransaction transaction, CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.search_index_state AS state (aggregate_type, aggregate_id, source_version, indexed_at)
            SELECT document.kind, document.id, 0, now()
            FROM unnest(@kinds::text[], @ids::uuid[]) AS document(kind, id)
            ORDER BY document.kind, document.id
            ON CONFLICT (aggregate_type, aggregate_id) DO UPDATE SET indexed_at = state.indexed_at
            """, new
        {
            kinds = documents.Select(document => document.DocKind).ToArray(),
            ids = documents.Select(document => document.Id).ToArray()
        }, transaction.Transaction, cancellationToken: ct));
}
