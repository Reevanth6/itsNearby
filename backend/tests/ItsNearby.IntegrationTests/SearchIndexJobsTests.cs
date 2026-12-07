using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-030 (07 SD-5/SD-7, EVT-14, DEC-018): the category reindex and the rebuild rewrite documents in batches, one
/// job per batch.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchIndexJobsTests(PostgresFixture database) : SearchIndexingTestBase(database)
{
    [Fact]
    public async Task A_category_reindex_rewrites_the_documents_in_the_categories_a_batch_per_job()
    {
        // EVT-14, 07 SD-5: a new alias becomes the documents' B-weight text, two documents per job here. The second
        // page is full, so a third job looks for more and finds none.
        await CancelQueuedSearchJobsAsync();
        var categoryId = await CreateTestCategoryAsync("zqfanwala");
        try
        {
            var inCategory = Enumerable.Range(0, 4).Select(_ => Offer() with { CategoryIds = [categoryId] }).ToList();
            var elsewhere = Offer() with { CategoryIds = [Guid.CreateVersion7()] };
            foreach (var facts in inCategory.Append(elsewhere))
            {
                Offers.Put(facts);
                await DeliverAsync(Indexer(), OfferChanged, facts.Id);
            }
            await AddAliasAsync(categoryId, "zqpankha");
            await EnqueueAsync(CategoryReindexJob.FirstBatch([categoryId], Guid.CreateVersion7()));

            var jobsRun = await RunSearchJobsAsync(batchSize: 2);

            Assert.Equal(3, jobsRun);
            foreach (var facts in inCategory)
            {
                Assert.Equal(2L, (await ReadDocumentAsync(facts.Id)).DocVersion);
                Assert.Equal("B", (await ReadTextWeightsAsync(facts.Id))["zqpankha"]);
            }
            Assert.Equal(1L, (await ReadDocumentAsync(elsewhere.Id)).DocVersion);
        }
        finally
        {
            await DeleteTestCategoryAsync(categoryId);
        }
    }

    [Fact]
    public async Task A_rebuild_rewrites_every_document_of_a_kind_and_deletes_those_its_source_lacks()
    {
        // 07 SD-7 ReindexAll, in batches of two: the source has a, c, d and e; the index has the orphan b and c. The
        // first job sees a, b and c and stops after b, so no job writes more than a batch.
        await ResetSearchTablesAsync();
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).Order(UuidOrder.Instance).ToArray();
        foreach (var id in new[] { ids[1], ids[2] })
        {
            Offers.Put(Offer(id));
            await DeliverAsync(Indexer(), OfferChanged, id);
        }
        Offers.Remove(ids[1]);
        foreach (var id in new[] { ids[0], ids[3], ids[4] }) Offers.Put(Offer(id));
        var correlationId = Guid.CreateVersion7();
        await EnqueueAsync(new NewJob(SearchRebuildJob.JobTypeName,
            new SearchRebuildPayload(DocKinds.Offer, Guid.Empty), CorrelationId: correlationId,
            Queue: SearchIndexer.QueueName));

        var jobsRun = await RunSearchJobsAsync(batchSize: 2);

        Assert.Equal(3, jobsRun);
        Assert.Equal([Guid.Empty, ids[1], ids[3]], await ReadRebuildBatchStartsAsync(correlationId));
        Assert.Equal([ids[0], ids[2], ids[3], ids[4]], await ReadDocumentIdsAsync(DocKinds.Offer));
        Assert.Equal(2L, (await ReadDocumentAsync(ids[2])).DocVersion);
    }

    [Fact]
    public async Task A_rebuild_cuts_a_batch_at_the_batch_size_when_neither_page_is_full()
    {
        // 07 SD-7, batches of three: the source has a and c, the index the orphans b and d. Neither page is full but
        // together they hold four ids, so the first job's batch is a, b and c (writing a and c, deleting b) and the
        // second deletes d.
        await ResetSearchTablesAsync();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).Order(UuidOrder.Instance).ToArray();
        foreach (var id in new[] { ids[1], ids[3] })
        {
            Offers.Put(Offer(id));
            await DeliverAsync(Indexer(), OfferChanged, id);
            Offers.Remove(id);
        }
        foreach (var id in new[] { ids[0], ids[2] }) Offers.Put(Offer(id));
        var correlationId = Guid.CreateVersion7();
        await EnqueueAsync(new NewJob(SearchRebuildJob.JobTypeName,
            new SearchRebuildPayload(DocKinds.Offer, Guid.Empty), CorrelationId: correlationId,
            Queue: SearchIndexer.QueueName));

        var jobsRun = await RunSearchJobsAsync(batchSize: 3);

        Assert.Equal(2, jobsRun);
        Assert.Equal([Guid.Empty, ids[2]], await ReadRebuildBatchStartsAsync(correlationId));
        Assert.Equal([ids[0], ids[2]], await ReadDocumentIdsAsync(DocKinds.Offer));
        Assert.Equal((1L, 1L),
            ((await ReadDocumentAsync(ids[0])).DocVersion, (await ReadDocumentAsync(ids[2])).DocVersion));
    }

    [Fact]
    public async Task A_rebuild_of_a_kind_no_source_loads_fails()
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var rebuild = new SearchRebuildJob(new SearchDocumentWriter([Offers]), Scheduler(),
            new SearchIndexingOptions(), NullLogger<SearchRebuildJob>.Instance);
        var job = new JobExecution(Guid.CreateVersion7(), SearchRebuildJob.JobTypeName,
            JsonSerializer.Serialize(new SearchRebuildPayload(DocKinds.Branch, Guid.Empty), Jobs.PayloadJson),
            Attempt: 1, CorrelationId: null, connection, transaction);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rebuild.HandleAsync(job, CancellationToken.None));

        Assert.Equal("No search document source loads 'BRANCH' documents.", refusal.Message);
    }

    [Fact]
    public async Task Uuids_are_ordered_in_memory_as_postgres_orders_them()
    {
        // The rebuild cuts its batches in memory and pages in SQL; both must agree.
        var ids = Enumerable.Range(0, 64).Select(_ => Guid.NewGuid()).ToArray();
        await using var connection = await DataSource.OpenConnectionAsync();

        var postgresOrder = await connection.QueryAsync<Guid>(
            "SELECT id FROM unnest(@ids::uuid[]) AS id ORDER BY id", new { ids });

        Assert.Equal(postgresOrder, ids.Order(UuidOrder.Instance));
    }

    /// <summary>Where each of a rebuild's batches started, in uuid order.</summary>
    private async Task<IReadOnlyList<Guid>> ReadRebuildBatchStartsAsync(Guid correlationId) =>
        (await QueryAsync<string>("SELECT payload::text FROM platform.jobs WHERE correlation_id = @correlationId",
            new { correlationId }))
        .Select(payload => (JsonSerializer.Deserialize<SearchRebuildPayload>(payload, Jobs.PayloadJson)
            ?? throw new InvalidOperationException($"A rebuild job has no payload: {payload}")).AfterId)
        .Order(UuidOrder.Instance).ToList();

    private async Task<Guid> CreateTestCategoryAsync(string englishName)
    {
        var categoryId = Guid.CreateVersion7();
        var slug = $"test-{categoryId:N}";
        await ExecuteAsync("""
            INSERT INTO taxonomy.categories (id, slug, kind, depth, path)
            VALUES (@categoryId, @slug, 'PRODUCT', 0, @slug);
            INSERT INTO taxonomy.category_translations (category_id, locale, name)
            VALUES (@categoryId, 'en', @englishName);
            """, new { categoryId, slug, englishName });
        return categoryId;
    }

    private Task AddAliasAsync(Guid categoryId, string alias) => ExecuteAsync("""
        INSERT INTO taxonomy.category_aliases (id, category_id, locale, alias, normalized_alias, source)
        VALUES (@id, @categoryId, 'en', @alias, @alias, 'ADMIN')
        """, new { id = Guid.CreateVersion7(), categoryId, alias });

    private Task DeleteTestCategoryAsync(Guid categoryId) => ExecuteAsync("""
        DELETE FROM taxonomy.category_aliases WHERE category_id = @categoryId;
        DELETE FROM taxonomy.category_translations WHERE category_id = @categoryId;
        DELETE FROM taxonomy.categories WHERE id = @categoryId;
        """, new { categoryId });
}
