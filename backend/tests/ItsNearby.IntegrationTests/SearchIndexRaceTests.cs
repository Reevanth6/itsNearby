using Dapper;
using ItsNearby.Modules.Search;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-030 (CS-45, CS-46, CS-48, 07 SD-7): writers of one search document take turns on its
/// <c>search.search_index_state</c> row, and lock their documents in key order.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchIndexRaceTests(PostgresFixture database) : SearchIndexingTestBase(database)
{
    [Fact]
    public async Task Two_deliveries_for_one_document_take_turns_and_the_later_writes_the_newer_facts()
    {
        // CS-46/CS-48, 07 SD-7: the first holds the document's index state lock after reading version 1; the
        // source then moves to version 2 and the second delivery waits, then reads version 2.
        var facts = Offer() with { Title = "First", SourceVersion = 1 };
        Offers.Put(facts);
        var indexer = Indexer();
        var firstHasLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Offers.HoldNextLoad(async () =>
        {
            firstHasLoaded.SetResult();
            await release.Task;
        });
        await using var firstConnection = await DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();

        var firstDelivery = indexer.HandleAsync(Delivery(OfferChanged, facts.Id, firstConnection, firstTransaction),
            CancellationToken.None);
        bool isSecondWaiting;
        Task secondDelivery;
        try
        {
            await firstHasLoaded.Task.WaitAsync(TimeSpan.FromSeconds(20));
            Offers.Put(facts with { Title = "Second", SourceVersion = 2 });
            secondDelivery = DeliverAsync(indexer, OfferChanged, facts.Id);
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(DataSource, firstConnection.ProcessID);
        }
        finally
        {
            release.TrySetResult();
            await firstDelivery;
            await firstTransaction.CommitAsync();
        }
        await secondDelivery;

        Assert.True(isSecondWaiting);
        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(("Second", 2L, 2L), (document.Title, document.SourceVersion, document.DocVersion));
    }

    [Fact]
    public async Task A_writer_waiting_on_a_state_row_that_a_deletion_removes_inserts_it_again_and_writes()
    {
        // ST-060 design §13.4, CS-48: the first delivery deletes the document and its state row while the second waits
        // on that row; once the first commits, the second's INSERT … ON CONFLICT inserts the row again and writes
        // the source's facts, as they are by then.
        var facts = Offer() with { SourceVersion = 3 };
        Offers.Put(facts);
        var indexer = Indexer();
        await DeliverAsync(indexer, OfferChanged, facts.Id);
        Offers.Remove(facts.Id);
        var firstHasLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Offers.HoldNextLoad(async () =>
        {
            firstHasLoaded.SetResult();
            await release.Task;
        });
        await using var firstConnection = await DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();

        var removal = indexer.HandleAsync(Delivery(OfferChanged, facts.Id, firstConnection, firstTransaction),
            CancellationToken.None);
        bool isSecondWaiting;
        Task secondDelivery;
        try
        {
            await firstHasLoaded.Task.WaitAsync(TimeSpan.FromSeconds(20));
            secondDelivery = DeliverAsync(indexer, OfferChanged, facts.Id);
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(DataSource, firstConnection.ProcessID);
            Offers.Put(facts with { Title = "Back again", SourceVersion = 4 });
        }
        finally
        {
            release.TrySetResult();
            await removal;
            await firstTransaction.CommitAsync();
        }
        await secondDelivery;

        Assert.True(isSecondWaiting);
        Assert.Equal(("Back again", 4L), ((await ReadDocumentAsync(facts.Id)).Title,
            (await ReadDocumentAsync(facts.Id)).SourceVersion));
        Assert.Equal(4L, (await ReadIndexStateAsync(DocKinds.Offer, facts.Id)).SourceVersion);
    }

    [Fact]
    public async Task A_writer_locks_its_documents_in_key_order()
    {
        // CS-45: a writer waiting for one document holds no lock on a later one, so writers can't deadlock.
        var ids = Enumerable.Range(0, 2).Select(_ => Guid.NewGuid()).Order(UuidOrder.Instance).ToArray();
        foreach (var id in ids) Offers.Put(Offer(id));
        var writer = new SearchDocumentWriter([Offers]);
        var firstHasLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Offers.HoldNextLoad(async () =>
        {
            firstHasLoaded.SetResult();
            await release.Task;
        });
        await using var firstConnection = await DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();
        await using var secondConnection = await DataSource.OpenConnectionAsync();
        await using var secondTransaction = await secondConnection.BeginTransactionAsync();

        var firstWrite = writer.ReindexAsync([new(DocKinds.Offer, ids[0])], eventId: null,
            new IndexingTransaction(firstConnection, firstTransaction), CancellationToken.None);
        bool isSecondWaiting, isLaterDocumentFree;
        Task secondWrite;
        try
        {
            await firstHasLoaded.Task.WaitAsync(TimeSpan.FromSeconds(20));
            secondWrite = writer.ReindexAsync([new(DocKinds.Offer, ids[1]), new(DocKinds.Offer, ids[0])],
                eventId: null, new IndexingTransaction(secondConnection, secondTransaction), CancellationToken.None);
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(DataSource, firstConnection.ProcessID);
            isLaterDocumentFree = await CanLockIndexStateAsync(ids[1]);
        }
        finally
        {
            release.TrySetResult();
            await firstWrite;
            await firstTransaction.CommitAsync();
        }
        await secondWrite;
        await secondTransaction.CommitAsync();

        Assert.Equal((true, true), (isSecondWaiting, isLaterDocumentFree));
    }

    /// <summary>True when another transaction could create or lock the document's index state right now.</summary>
    private async Task<bool> CanLockIndexStateAsync(Guid id)
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await connection.ExecuteAsync("""
                SET LOCAL lock_timeout = '200ms';
                INSERT INTO search.search_index_state (aggregate_type, aggregate_id, source_version, indexed_at)
                VALUES ('OFFER', @id, 0, now())
                ON CONFLICT (aggregate_type, aggregate_id) DO UPDATE SET indexed_at = now()
                """, new { id }, transaction);
            return true;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            return false;
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }
}
