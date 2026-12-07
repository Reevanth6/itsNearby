using System.Collections.Concurrent;
using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-030 (07 SD-1..7, DEC-018): the search indexer writes search.search_documents from its document sources. Branch
/// and offer sources come with ST-051 and ST-060, so these tests use a test-only source with fresh ids per test.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchIndexerTests(PostgresFixture database)
{
    private const string OfferChanged = "Test.OfferChanged";
    private const string BranchChanged = "Test.BranchChanged";

    /// <summary>The Bengaluru centre and its geohash cells, as ST_GeoHash computes them.</summary>
    private static readonly GeoPoint BengaluruCentre = new(12.9716, 77.5946);

    private const string BengaluruCentreGeohash7 = "tdr1v9q";

    /// <summary>About 4.3 × 3.3 km around Koramangala.</summary>
    private const string KoramangalaSquare = """
        {"type":"Polygon","coordinates":[[[77.60,12.92],[77.64,12.92],[77.64,12.95],[77.60,12.95],[77.60,12.92]]]}
        """;

    private readonly TestClock _clock = new();
    private readonly TestDocumentSource _offers = new(DocKinds.Offer, OfferChanged);

    [Fact]
    public async Task An_event_writes_its_document_with_the_search_columns_built_from_the_source_facts()
    {
        // 07 SD-2 point, SD-4 geohash cells, SD-5 weighted and normalised text, SD-6 timestamps, SD-7 region.
        var (categoryId, categoryTerm) = await FirstSingleWordCategoryTermAsync();
        var priceConfirmedAt = DateTimeOffset.UtcNow.AddHours(-2);
        var facts = Offer() with
        {
            CategoryIds = [categoryId],
            Title = "Crompton  HighSpeed\u200C Fan",
            TitleKn = "ಫ್ಯಾನ್",
            Brand = "Crompton",
            Model = "HS-1200",
            IdentityKey = "crompton|hs-1200",
            Description = "Sweep 1200 mm",
            AttributesText = "white",
            PriceType = "FIXED",
            PriceAmount = 2499.50m,
            PriceConfirmedAt = priceConfirmedAt,
            StockStatus = "IN_STOCK",
            IsVerifiedProvider = true,
            RatingAvg = 4.25m,
            ReviewCount = 12,
            QualityScore = 0.5f,
            SourceVersion = 7
        };
        _offers.Put(facts);

        var changeEvent = await DeliverAsync(Indexer(), OfferChanged, facts.Id);

        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(
            (DocKinds.Offer, "BLR", "STOREFRONT", BengaluruCentre.Lat, BengaluruCentre.Lon, false),
            (document.DocKind, document.RegionCode, document.LocationType, document.Latitude!.Value,
                document.Longitude!.Value, document.HasCoverage));
        Assert.Equal((BengaluruCentreGeohash7[..6], BengaluruCentreGeohash7), (document.Geohash6, document.Geohash7));
        Assert.Equal("crompton highspeed fan ಫ್ಯಾನ್ crompton hs-1200", document.TrigramText);
        Assert.Equal(("FIXED", (decimal?)2499.50m, "IN_STOCK", (decimal?)4.25m, 12, true), (document.PriceType,
            document.PriceAmount, document.StockStatus, document.RatingAvg, document.ReviewCount,
            document.IsVerifiedProvider));
        Assert.Equal(priceConfirmedAt.ToUnixTimeMilliseconds(),
            new DateTimeOffset(document.PriceConfirmedAt!.Value, TimeSpan.Zero).ToUnixTimeMilliseconds());
        Assert.Equal((true, 7L, 1L), (document.IsSearchable, document.SourceVersion, document.DocVersion));
        var weightsByWord = await ReadTextWeightsAsync(facts.Id);
        Assert.Equal("A", weightsByWord["crompton"]);
        Assert.Equal("A", weightsByWord["ಫ್ಯಾನ್"]);
        Assert.Contains("B", weightsByWord[categoryTerm]);
        Assert.Equal("C", weightsByWord["sweep"]);
        Assert.Equal((7L, (Guid?)changeEvent.Id), await ReadIndexStateAsync(DocKinds.Offer, facts.Id));
    }

    [Fact]
    public async Task A_service_area_document_keeps_its_coverage_and_takes_its_cells_from_the_coverage_centre()
    {
        // 07 SD-3/SD-4, LOC-05.1: no point; the cells come from the generalised polygon, never a private base.
        var facts = Offer() with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = KoramangalaSquare
        };
        _offers.Put(facts);

        await DeliverAsync(Indexer(), OfferChanged, facts.Id);

        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(((double?)null, (double?)null, true),
            (document.Latitude, document.Longitude, document.HasCoverage));
        Assert.InRange(document.CoverageAreaKm2!.Value, 14.0f, 14.8f);
        Assert.Equal(await GeohashAsync(new GeoPoint(12.935, 77.62)), document.Geohash7);
        Assert.True(await CoversAsync(facts.Id, new GeoPoint(12.93, 77.61)));
    }

    [Fact]
    public async Task The_table_refuses_a_point_on_a_service_area_only_document()
    {
        // LOC-05.1: a service-area-only provider's location is private, so a source bug can't publish it.
        var facts = Offer() with { LocationType = "SERVICE_AREA_ONLY", CoverageGeoJson = KoramangalaSquare };
        _offers.Put(facts);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => DeliverAsync(Indexer(), OfferChanged,
            facts.Id));

        Assert.Equal("ck_sd_service_area_has_no_point", refusal.ConstraintName);
        Assert.Null(await TryReadDocumentAsync(facts.Id));
    }

    [Fact]
    public async Task An_older_source_version_never_overwrites_a_newer_one_and_the_same_version_is_rewritten()
    {
        // 07 SD-7: idempotent upserts ordered by (id, source_version).
        var facts = Offer() with { Title = "Version two", SourceVersion = 2 };
        _offers.Put(facts);
        var indexer = Indexer();

        await DeliverAsync(indexer, OfferChanged, facts.Id);
        await DeliverAsync(indexer, OfferChanged, facts.Id);
        _offers.Put(facts with { Title = "Version one", SourceVersion = 1 });
        await DeliverAsync(indexer, OfferChanged, facts.Id);

        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(("Version two", 2L, 2L), (document.Title, document.SourceVersion, document.DocVersion));
        Assert.Equal(2L, (await ReadIndexStateAsync(DocKinds.Offer, facts.Id)).SourceVersion);
    }

    [Fact]
    public async Task A_document_its_source_no_longer_has_is_deleted()
    {
        var facts = Offer() with { SourceVersion = 3 };
        _offers.Put(facts);
        var indexer = Indexer();
        await DeliverAsync(indexer, OfferChanged, facts.Id);

        _offers.Remove(facts.Id);
        var removal = await DeliverAsync(indexer, OfferChanged, facts.Id);

        Assert.Null(await TryReadDocumentAsync(facts.Id));
        Assert.Equal((3L, (Guid?)removal.Id), await ReadIndexStateAsync(DocKinds.Offer, facts.Id));
    }

    [Theory]
    [InlineData(true, "ACTIVE", 0, true)]
    [InlineData(true, "TEMPORARILY_CLOSED", 0, true)]
    [InlineData(false, "ACTIVE", 0, false)]
    [InlineData(true, "SUSPENDED", 0, false)]
    [InlineData(true, "ACTIVE", -1, false)]
    [InlineData(true, "ACTIVE", 24, true)]
    public async Task A_document_is_searchable_only_while_published_not_suspended_and_not_expired(bool isPublished,
        string operationalStatus, int validForHours, bool isSearchable)
    {
        // 03 §3.13 is_searchable; validForHours 0 means no expiry.
        var facts = Offer() with
        {
            IsPublished = isPublished,
            OperationalStatus = operationalStatus,
            ValidUntil = validForHours == 0 ? null : DateTimeOffset.UtcNow.AddHours(validForHours)
        };
        _offers.Put(facts);

        await DeliverAsync(Indexer(), OfferChanged, facts.Id);

        Assert.Equal(isSearchable, (await ReadDocumentAsync(facts.Id)).IsSearchable);
    }

    [Fact]
    public async Task An_event_rewrites_the_documents_of_every_kind_its_sources_say_it_changed()
    {
        // A branch's update also changes its offers' documents (ST-051); sources of other events aren't asked.
        var branches = new TestDocumentSource(DocKinds.Branch, BranchChanged);
        var offer = Offer();
        var branch = Offer(offer.BranchId) with { Title = "Sri Lakshmi Electricals" };
        _offers.Put(offer);
        branches.Put(branch);
        branches.ChangedBy = changeEvent =>
            [new(DocKinds.Branch, changeEvent.AggregateId), new(DocKinds.Offer, offer.Id)];

        await DeliverAsync(Indexer(branches), BranchChanged, branch.Id);

        Assert.Equal(DocKinds.Branch, (await ReadDocumentAsync(branch.Id)).DocKind);
        Assert.Equal(DocKinds.Offer, (await ReadDocumentAsync(offer.Id)).DocKind);
        Assert.Equal((1, 0), (branches.ChangedByCalls, _offers.ChangedByCalls));
    }

    [Fact]
    public async Task Documents_of_a_kind_no_source_loads_are_left_as_they_are()
    {
        // DEC-018 §3: seeded documents stay until their kind has a source.
        var branches = new TestDocumentSource(DocKinds.Branch, BranchChanged);
        var branch = Offer();
        branches.Put(branch);
        await DeliverAsync(Indexer(branches), BranchChanged, branch.Id);
        var offer = Offer();
        _offers.Put(offer);
        _offers.ChangedBy = changeEvent =>
            [new(DocKinds.Offer, changeEvent.AggregateId), new(DocKinds.Branch, branch.Id)];

        await DeliverAsync(Indexer(), OfferChanged, offer.Id);

        Assert.Equal(1L, (await ReadDocumentAsync(branch.Id)).DocVersion);
        Assert.Equal(1L, (await ReadDocumentAsync(offer.Id)).DocVersion);
    }

    [Fact]
    public async Task A_source_returning_a_document_not_asked_for_fails_the_delivery()
    {
        var facts = Offer();
        var stray = Offer();
        _offers.Put(facts);
        _offers.Stray = stray;

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(Indexer(), OfferChanged, facts.Id));

        Assert.Equal($"The 'OFFER' source returned document {stray.Id}, which wasn't asked for.", refusal.Message);
        Assert.Null(await TryReadDocumentAsync(facts.Id));
    }

    [Fact]
    public void A_writer_takes_one_source_per_kind_and_names_a_missing_one()
    {
        var duplicate = Assert.Throws<InvalidOperationException>(() =>
            new SearchDocumentWriter([_offers, new TestDocumentSource(DocKinds.Offer)]));
        var missing = Assert.Throws<InvalidOperationException>(() =>
            new SearchDocumentWriter([_offers]).SourceFor(DocKinds.Branch));

        Assert.Equal("Two search document sources load 'OFFER' documents.", duplicate.Message);
        Assert.Equal("No search document source loads 'BRANCH' documents.", missing.Message);
    }

    [Fact]
    public void The_indexer_consumes_its_sources_events_and_taxonomy_changes_on_the_search_index_queue()
    {
        // ARC-04.5 consumer, ARC-04.7 queue, 03 §2: Search consumes TaxonomyChanged.
        var indexer = Indexer(new TestDocumentSource(DocKinds.Branch, BranchChanged));

        Assert.Equal(("search-indexer", "search-index"), (indexer.ConsumerName, indexer.Queue));
        Assert.Equal(new HashSet<string> { OfferChanged, BranchChanged, TaxonomyEvents.TaxonomyChanged },
            indexer.EventTypes);
    }

    [Fact]
    public async Task A_taxonomy_change_queues_a_category_reindex_on_the_search_index_queue()
    {
        // EVT-14: the delivery only queues the first batch; the batches run as their own jobs.
        await CancelQueuedSearchJobsAsync();
        var categoryIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };

        var changeEvent = await DeliverAsync(Indexer(), TaxonomyEvents.TaxonomyChanged, Guid.Empty,
            JsonSerializer.Serialize(new TaxonomyChangedPayload(categoryIds, "ALIASES"), WebJson));

        var job = Assert.Single(await ReadQueuedSearchJobsAsync());
        Assert.Equal((CategoryReindexJob.JobTypeName, "search-index", changeEvent.CorrelationId),
            (job.Type, job.Queue, job.CorrelationId!.Value));
        var firstBatch = JsonSerializer.Deserialize<CategoryReindexPayload>(job.Payload, WebJson)!;
        Assert.Equal(categoryIds, firstBatch.CategoryIds);
        Assert.Equal(Guid.Empty, firstBatch.AfterId);
        await CancelQueuedSearchJobsAsync();
    }

    [Fact]
    public async Task A_taxonomy_change_without_a_payload_fails_the_delivery()
    {
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(Indexer(), TaxonomyEvents.TaxonomyChanged, Guid.Empty, "null"));

        Assert.EndsWith("has no payload.", refusal.Message);
    }

    [Fact]
    public async Task A_category_reindex_rewrites_the_documents_in_the_categories_a_batch_per_job()
    {
        // EVT-14, 07 SD-5: a new alias becomes the documents' B-weight text, two documents per job here.
        await CancelQueuedSearchJobsAsync();
        var categoryId = await CreateTestCategoryAsync("zqfanwala");
        try
        {
            var inCategory = Enumerable.Range(0, 3).Select(_ => Offer() with { CategoryIds = [categoryId] }).ToList();
            var elsewhere = Offer() with { CategoryIds = [Guid.CreateVersion7()] };
            foreach (var facts in inCategory.Append(elsewhere))
            {
                _offers.Put(facts);
                await DeliverAsync(Indexer(), OfferChanged, facts.Id);
            }
            await AddAliasAsync(categoryId, "zqpankha");
            await EnqueueAsync(CategoryReindexJob.FirstBatch([categoryId], Guid.CreateVersion7()));

            var jobsRun = await RunSearchJobsAsync(batchSize: 2);

            Assert.Equal(2, jobsRun);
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
        // 07 SD-7 ReindexAll, in batches of two: the source has a, c, d and e; the index has the orphan b and c.
        await ResetSearchTablesAsync();
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).Order(UuidOrder.Instance).ToArray();
        foreach (var id in new[] { ids[1], ids[2] })
        {
            _offers.Put(Offer(id));
            await DeliverAsync(Indexer(), OfferChanged, id);
        }
        _offers.Remove(ids[1]);
        foreach (var id in new[] { ids[0], ids[3], ids[4] }) _offers.Put(Offer(id));
        await EnqueueAsync(new NewJob(SearchRebuildJob.JobTypeName,
            new SearchRebuildPayload(DocKinds.Offer, Guid.Empty), Queue: SearchIndexer.QueueName));

        var jobsRun = await RunSearchJobsAsync(batchSize: 2);

        Assert.Equal(3, jobsRun);
        Assert.Equal([ids[0], ids[2], ids[3], ids[4]], await ReadDocumentIdsAsync(DocKinds.Offer));
        Assert.Equal(2L, (await ReadDocumentAsync(ids[2])).DocVersion);
    }

    [Fact]
    public async Task A_rebuild_of_a_kind_no_source_loads_fails()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var rebuild = new SearchRebuildJob(new SearchDocumentWriter([_offers]), Scheduler(),
            new SearchIndexingOptions(), NullLogger<SearchRebuildJob>.Instance);
        var job = new JobExecution(Guid.CreateVersion7(), SearchRebuildJob.JobTypeName,
            JsonSerializer.Serialize(new SearchRebuildPayload(DocKinds.Branch, Guid.Empty), Jobs.PayloadJson),
            Attempt: 1, CorrelationId: null, connection, transaction);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rebuild.HandleAsync(job, CancellationToken.None));

        Assert.Equal("No search document source loads 'BRANCH' documents.", refusal.Message);
    }

    [Fact]
    public async Task Two_deliveries_for_one_document_take_turns_and_the_later_writes_the_newer_facts()
    {
        // CS-46/CS-48, 07 SD-7: the first holds the document's index state lock after reading version 1; the
        // source then moves to version 2 and the second delivery waits, then reads version 2.
        var facts = Offer() with { Title = "First", SourceVersion = 1 };
        _offers.Put(facts);
        var indexer = Indexer();
        var firstHasLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _offers.HoldNextLoad(async () =>
        {
            firstHasLoaded.SetResult();
            await release.Task;
        });
        await using var firstConnection = await database.DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();

        var firstDelivery = indexer.HandleAsync(Delivery(OfferChanged, facts.Id, firstConnection, firstTransaction),
            CancellationToken.None);
        bool isSecondWaiting;
        Task secondDelivery;
        try
        {
            await firstHasLoaded.Task.WaitAsync(TimeSpan.FromSeconds(20));
            _offers.Put(facts with { Title = "Second", SourceVersion = 2 });
            secondDelivery = DeliverAsync(indexer, OfferChanged, facts.Id);
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource,
                firstConnection.ProcessID);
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
    public async Task A_writer_locks_its_documents_in_key_order()
    {
        // CS-45: a writer waiting for one document holds no lock on a later one, so writers can't deadlock.
        var ids = Enumerable.Range(0, 2).Select(_ => Guid.NewGuid()).Order(UuidOrder.Instance).ToArray();
        foreach (var id in ids) _offers.Put(Offer(id));
        var writer = new SearchDocumentWriter([_offers]);
        var firstHasLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _offers.HoldNextLoad(async () =>
        {
            firstHasLoaded.SetResult();
            await release.Task;
        });
        await using var firstConnection = await database.DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();
        await using var secondConnection = await database.DataSource.OpenConnectionAsync();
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
            isSecondWaiting = await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource,
                firstConnection.ProcessID);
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

    [Fact]
    public async Task Uuids_are_ordered_in_memory_as_postgres_orders_them()
    {
        // The rebuild cuts its batches in memory and pages in SQL; both must agree.
        var ids = Enumerable.Range(0, 64).Select(_ => Guid.NewGuid()).ToArray();
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var postgresOrder = await connection.QueryAsync<Guid>(
            "SELECT id FROM unnest(@ids::uuid[]) AS id ORDER BY id", new { ids });

        Assert.Equal(postgresOrder, ids.Order(UuidOrder.Instance));
    }

    [Fact]
    public async Task An_outbox_event_reaches_the_indexer_through_its_delivery_job()
    {
        // ARC-04.5 end to end: outbox row → dispatcher → delivery job on search-index → document.
        var eventType = $"Test.OfferChanged.{Guid.NewGuid():N}";
        var offers = new TestDocumentSource(DocKinds.Offer, eventType);
        var facts = Offer();
        offers.Put(facts);
        var indexer = new SearchIndexer(new SearchDocumentWriter([offers]), Scheduler());
        var eventId = await WriteOutboxEventAsync(eventType, facts.Id);
        var dispatcher = new OutboxDispatcher(database.DataSource, [indexer], Queues(Jobs.DefaultQueue,
            SearchIndexer.QueueName), Scheduler(), NullLogger<OutboxDispatcher>.Instance);

        for (var cycle = 0; cycle < 100 && !await IsPublishedAsync(eventId); cycle++)
            await dispatcher.DispatchBatchAsync(CancellationToken.None);
        var delivery = new EventDeliveryJob(indexer);
        var hasRun = await CreateRunner().RunNextAsync(
            new Dictionary<string, IJobHandler> { [delivery.JobType] = delivery }, CancellationToken.None);

        Assert.True(hasRun);
        Assert.Equal((1L, (Guid?)eventId), await ReadIndexStateAsync(DocKinds.Offer, facts.Id));
    }

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static SearchDocumentFacts Offer(Guid? id = null) => new()
    {
        Id = id ?? Guid.CreateVersion7(),
        BranchId = Guid.CreateVersion7(),
        BusinessId = Guid.CreateVersion7(),
        CategoryIds = [],
        RegionCode = "BLR",
        LocationType = "STOREFRONT",
        PublicPoint = BengaluruCentre,
        Title = "Ceiling fan",
        IsVerifiedProvider = false,
        ManagementStatus = "MANAGED",
        OperationalStatus = "ACTIVE",
        IsPublished = true,
        SourceVersion = 1
    };

    private SearchIndexer Indexer(params TestDocumentSource[] otherSources) =>
        new(new SearchDocumentWriter([_offers, .. otherSources]), Scheduler());

    private JobScheduler Scheduler() => new(new UuidV7Generator(), _clock);

    private JobRunner CreateRunner() => new(SearchIndexer.QueueName, database.DataSource, [], _clock,
        new UuidV7Generator(), NullLogger<JobRunner>.Instance);

    private static JobQueues Queues(params string[] queues) => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(queues.Select(queue =>
            KeyValuePair.Create($"{JobQueues.Section}:{queue}", (string?)"1")))
        .Build());

    private static EventDelivery Delivery(string eventType, Guid aggregateId, NpgsqlConnection connection,
        NpgsqlTransaction transaction, string payloadJson = "{}") =>
        new(new IntegrationEvent(Guid.CreateVersion7(), eventType, 1, "Test", aggregateId, DateTimeOffset.UtcNow,
            Guid.CreateVersion7(), CausationId: null, ActorUserId: null, payloadJson), connection, transaction);

    /// <summary>Delivers an event to the indexer in a transaction of its own and commits it.</summary>
    private async Task<IntegrationEvent> DeliverAsync(SearchIndexer indexer, string eventType, Guid aggregateId,
        string payloadJson = "{}")
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var delivery = Delivery(eventType, aggregateId, connection, transaction, payloadJson);
        await indexer.HandleAsync(delivery, CancellationToken.None);
        await transaction.CommitAsync();
        return delivery.Event;
    }

    /// <summary>
    /// Runs the queued search jobs on the search-index queue until none is due, and checks every one succeeded.
    /// </summary>
    private async Task<int> RunSearchJobsAsync(int batchSize)
    {
        var writer = new SearchDocumentWriter([_offers]);
        var options = new SearchIndexingOptions { BatchSize = batchSize };
        IJobHandler[] handlers =
        [
            new CategoryReindexJob(writer, Scheduler(), options),
            new SearchRebuildJob(writer, Scheduler(), options, NullLogger<SearchRebuildJob>.Instance)
        ];
        var handlersByType = handlers.ToDictionary(handler => handler.JobType);
        var runner = CreateRunner();
        var jobsRun = 0;
        while (jobsRun < 20 && await runner.RunNextAsync(handlersByType, CancellationToken.None)) jobsRun++;

        var unfinished = await QueryAsync<string>("""
            SELECT coalesce(last_error, status) FROM platform.jobs
            WHERE type LIKE 'search.%' AND status NOT IN ('SUCCEEDED', 'CANCELLED')
            """);
        Assert.Empty(unfinished);
        return jobsRun;
    }

    private Task EnqueueAsync(NewJob job) => InTransactionAsync((connection, transaction) =>
        Scheduler().EnqueueAsync(connection, transaction, job, CancellationToken.None));

    /// <summary>Earlier tests' search jobs must not run in this one.</summary>
    private Task CancelQueuedSearchJobsAsync() => ExecuteAsync(CancelQueuedSearchJobsSql);

    private Task ResetSearchTablesAsync() => ExecuteAsync(CancelQueuedSearchJobsSql + """

        DELETE FROM search.search_documents;
        DELETE FROM search.search_index_state;
        """);

    private const string CancelQueuedSearchJobsSql = """
        UPDATE platform.jobs SET status = 'CANCELLED'
        WHERE type LIKE 'search.%' AND status IN ('QUEUED', 'RUNNING');
        """;

    private async Task<IReadOnlyList<QueuedJob>> ReadQueuedSearchJobsAsync() => await QueryAsync<QueuedJob>("""
        SELECT type, queue, payload::text AS payload, correlation_id AS correlationId FROM platform.jobs
        WHERE type LIKE 'search.%' AND status = 'QUEUED'
        """);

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

    private async Task<(Guid CategoryId, string Term)> FirstSingleWordCategoryTermAsync() =>
        (await QueryAsync<(Guid, string)>("""
            SELECT category_id, search.normalize_search_text(term) FROM taxonomy.v_public_category_terms
            WHERE locale = 'en' AND term ~ '^[A-Za-z]+$' ORDER BY category_id, term LIMIT 1
            """)).Single();

    private async Task<StoredDocument> ReadDocumentAsync(Guid id) =>
        await TryReadDocumentAsync(id) ?? throw new InvalidOperationException($"Document {id} isn't stored.");

    private async Task<StoredDocument?> TryReadDocumentAsync(Guid id) =>
        (await QueryAsync<StoredDocument>("""
            SELECT doc_kind AS docKind, region_code AS regionCode, location_type AS locationType,
                   ST_Y(public_point::geometry) AS latitude, ST_X(public_point::geometry) AS longitude,
                   coverage IS NOT NULL AS hasCoverage, coverage_area_km2 AS coverageAreaKm2, geohash6, geohash7,
                   title, trigram_text AS trigramText, price_type AS priceType, price_amount AS priceAmount,
                   price_confirmed_at AS priceConfirmedAt, stock_status AS stockStatus, rating_avg AS ratingAvg,
                   review_count AS reviewCount, is_verified_provider AS isVerifiedProvider,
                   is_searchable AS isSearchable, source_version AS sourceVersion, doc_version AS docVersion
            FROM search.search_documents WHERE id = @id
            """, new { id })).SingleOrDefault();

    /// <summary>Each word of the document's tsv and its weights, each weight once ("A", "AB").</summary>
    private async Task<Dictionary<string, string>> ReadTextWeightsAsync(Guid id) =>
        (await QueryAsync<(string Word, string Weights)>("""
            SELECT word.lexeme,
                   (SELECT string_agg(DISTINCT weight, '' ORDER BY weight) FROM unnest(word.weights) AS weight)
            FROM search.search_documents, unnest(tsv) AS word WHERE id = @id
            """, new { id })).ToDictionary(word => word.Word, word => word.Weights);

    private async Task<(long SourceVersion, Guid? LastEventId)> ReadIndexStateAsync(string docKind, Guid id) =>
        (await QueryAsync<(long, Guid?)>("""
            SELECT source_version, last_event_id FROM search.search_index_state
            WHERE aggregate_type = @docKind AND aggregate_id = @id
            """, new { docKind, id })).Single();

    private async Task<IReadOnlyList<Guid>> ReadDocumentIdsAsync(string docKind) => await QueryAsync<Guid>(
        "SELECT id FROM search.search_documents WHERE doc_kind = @docKind ORDER BY id", new { docKind });

    private async Task<string> GeohashAsync(GeoPoint point) => (await QueryAsync<string>(
        "SELECT ST_GeoHash(ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326), 7)", point)).Single();

    private async Task<bool> CoversAsync(Guid id, GeoPoint point) => (await QueryAsync<bool>("""
        SELECT ST_Covers(coverage, ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography)
        FROM search.search_documents WHERE id = @id
        """, new { id, point.Lat, point.Lon })).Single();

    /// <summary>True when another transaction could create or lock the document's index state right now.</summary>
    private async Task<bool> CanLockIndexStateAsync(Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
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

    private async Task<Guid> WriteOutboxEventAsync(string eventType, Guid aggregateId)
    {
        await InTransactionAsync((connection, transaction) => new OutboxWriter(new UuidV7Generator()).WriteAsync(
            connection, transaction, eventType, "Test", aggregateId, new { }, Guid.CreateVersion7()));
        return (await QueryAsync<Guid>("SELECT id FROM platform.outbox_events WHERE type = @eventType",
            new { eventType })).Single();
    }

    private async Task<bool> IsPublishedAsync(Guid eventId) => (await QueryAsync<bool>(
        "SELECT published_at IS NOT NULL FROM platform.outbox_events WHERE id = @eventId", new { eventId })).Single();

    private async Task InTransactionAsync(Func<NpgsqlConnection, NpgsqlTransaction, Task> work)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await work(connection, transaction);
        await transaction.CommitAsync();
    }

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    private sealed record StoredDocument(string DocKind, string RegionCode, string LocationType, double? Latitude,
        double? Longitude, bool HasCoverage, float? CoverageAreaKm2, string? Geohash6, string? Geohash7, string Title,
        string TrigramText, string? PriceType, decimal? PriceAmount, DateTime? PriceConfirmedAt, string? StockStatus,
        decimal? RatingAvg, int ReviewCount, bool IsVerifiedProvider, bool IsSearchable, long SourceVersion,
        long DocVersion);

    private sealed record QueuedJob(string Type, string Queue, string Payload, Guid? CorrelationId);

    /// <summary>
    /// A test-only document source (DEC-018): facts kept in memory, where ST-051's and ST-060's sources will read
    /// them from their modules' public views.
    /// </summary>
    private sealed class TestDocumentSource(string docKind, params string[] eventTypes) : ISearchDocumentSource
    {
        private readonly ConcurrentDictionary<Guid, SearchDocumentFacts> _facts = new();
        private Func<Task>? _afterNextLoad;
        private int _changedByCalls;

        public string DocKind => docKind;

        public IReadOnlySet<string> EventTypes { get; } = eventTypes.ToHashSet();

        /// <summary>The documents an event changes; by default the event's aggregate, of this kind.</summary>
        public Func<IntegrationEvent, IReadOnlyCollection<SearchDocumentKey>> ChangedBy { get; set; } =
            changeEvent => [new(docKind, changeEvent.AggregateId)];

        public int ChangedByCalls => _changedByCalls;

        /// <summary>A document every load also returns, though nobody asked for it.</summary>
        public SearchDocumentFacts? Stray { get; set; }

        public void Put(SearchDocumentFacts facts) => _facts[facts.Id] = facts;

        public void Remove(Guid id) => _facts.TryRemove(id, out _);

        /// <summary>The next load runs this after reading, before returning: a race test's gate.</summary>
        public void HoldNextLoad(Func<Task> afterLoad) => _afterNextLoad = afterLoad;

        public Task<IReadOnlyCollection<SearchDocumentKey>> DocumentsChangedByAsync(IntegrationEvent changeEvent,
            IndexingTransaction transaction, CancellationToken ct)
        {
            Interlocked.Increment(ref _changedByCalls);
            return Task.FromResult(ChangedBy(changeEvent));
        }

        public async Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(IReadOnlyCollection<Guid> documentIds,
            IndexingTransaction transaction, CancellationToken ct)
        {
            List<SearchDocumentFacts> loaded =
                [.. documentIds.Select(id => _facts.GetValueOrDefault(id)).OfType<SearchDocumentFacts>()];
            if (Stray is not null) loaded.Add(Stray);
            var afterLoad = Interlocked.Exchange(ref _afterNextLoad, null);
            if (afterLoad is not null) await afterLoad();
            return loaded;
        }

        public Task<IReadOnlyList<Guid>> ListIdsAsync(Guid afterId, int limit, IndexingTransaction transaction,
            CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(_facts.Keys.Where(id => UuidOrder.Instance.Compare(id, afterId) > 0)
                .Order(UuidOrder.Instance).Take(limit).ToList());
    }
}
