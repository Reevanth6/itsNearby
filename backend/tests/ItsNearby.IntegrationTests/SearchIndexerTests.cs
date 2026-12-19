using System.Text.Json;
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
/// ST-030 (07 SD-1..7, DEC-018): the search indexer writes search.search_documents from its document sources. The
/// category reindex and rebuild jobs are in <see cref="SearchIndexJobsTests"/>, the races in
/// <see cref="SearchIndexRaceTests"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchIndexerTests(PostgresFixture database) : SearchIndexingTestBase(database)
{
    /// <summary>The Bengaluru centre's geohash cell, as ST_GeoHash computes it.</summary>
    private const string BengaluruCentreGeohash7 = "tdr1v9q";

    /// <summary>About 4.3 × 3.3 km around Koramangala.</summary>
    private const string KoramangalaSquare = """
        {"type":"Polygon","coordinates":[[[77.60,12.92],[77.64,12.92],[77.64,12.95],[77.60,12.95],[77.60,12.92]]]}
        """;

    [Fact]
    public async Task An_event_writes_its_document_with_the_search_columns_built_from_the_source_facts()
    {
        // 07 SD-2 point, SD-4 geohash cells, SD-5 weighted and normalised text, SD-6 timestamps, SD-7 region.
        var (categoryId, categoryTerm) = await FirstSingleWordCategoryTermAsync();
        // Whole milliseconds: Postgres rounds ticks to microseconds, which can carry into the next millisecond.
        var priceConfirmedAt = DateTimeOffset.FromUnixTimeMilliseconds(
            DateTimeOffset.UtcNow.AddHours(-2).ToUnixTimeMilliseconds());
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
        Offers.Put(facts);

        var changeEvent = await DeliverAsync(Indexer(), OfferChanged, facts.Id);

        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(
            (DocKinds.Offer, "BLR", "STOREFRONT", BengaluruCentre.Lat, BengaluruCentre.Lon, false),
            (document.DocKind, document.RegionCode, document.LocationType, document.Latitude!.Value,
                document.Longitude!.Value, document.HasCoverage));
        Assert.Equal((BengaluruCentreGeohash7[..6], BengaluruCentreGeohash7), (document.Geohash6, document.Geohash7));
        // DB-00.13: the Kannada title in Latin letters too, so "phyaan" typed in Latin finds "ಫ್ಯಾನ್".
        Assert.Equal("crompton highspeed fan ಫ್ಯಾನ್ phyaan crompton hs-1200", document.TrigramText);
        Assert.Equal(["phyaan"], await QueryAsync<string>(
            "SELECT search_text_translit FROM search.search_documents WHERE id = @id", new { id = facts.Id }));
        Assert.Equal(("FIXED", (decimal?)2499.50m, "IN_STOCK", (decimal?)4.25m, 12, true), (document.PriceType,
            document.PriceAmount, document.StockStatus, document.RatingAvg, document.ReviewCount,
            document.IsVerifiedProvider));
        Assert.Equal(priceConfirmedAt.ToUnixTimeMilliseconds(),
            new DateTimeOffset(document.PriceConfirmedAt!.Value, TimeSpan.Zero).ToUnixTimeMilliseconds());
        Assert.Equal((true, 7L, 1L), (document.IsSearchable, document.SourceVersion, document.DocVersion));
        var weightsByWord = await ReadTextWeightsAsync(facts.Id);
        Assert.Equal("A", weightsByWord["crompton"]);
        Assert.Equal("A", weightsByWord["ಫ್ಯಾನ್"]);
        Assert.Equal("A", weightsByWord["phyaan"]);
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
        Offers.Put(facts);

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
        Offers.Put(facts);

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
        Offers.Put(facts);
        var indexer = Indexer();

        await DeliverAsync(indexer, OfferChanged, facts.Id);
        await DeliverAsync(indexer, OfferChanged, facts.Id);
        Offers.Put(facts with { Title = "Version one", SourceVersion = 1 });
        await DeliverAsync(indexer, OfferChanged, facts.Id);

        var document = await ReadDocumentAsync(facts.Id);
        Assert.Equal(("Version two", 2L, 2L), (document.Title, document.SourceVersion, document.DocVersion));
        Assert.Equal(2L, (await ReadIndexStateAsync(DocKinds.Offer, facts.Id)).SourceVersion);
    }

    [Fact]
    public async Task A_document_its_source_no_longer_has_is_deleted_with_its_index_state()
    {
        // ST-060 design §13.4: the state table holds one row a live document, so a purged offer leaves nothing.
        var facts = Offer() with { SourceVersion = 3 };
        Offers.Put(facts);
        var indexer = Indexer();
        await DeliverAsync(indexer, OfferChanged, facts.Id);
        var stateBefore = await ReadIndexStateAsync(DocKinds.Offer, facts.Id);

        Offers.Remove(facts.Id);
        await DeliverAsync(indexer, OfferChanged, facts.Id);

        Assert.Null(await TryReadDocumentAsync(facts.Id));
        Assert.Equal(3L, stateBefore.SourceVersion);
        Assert.Empty(await QueryAsync<Guid>("""
            SELECT aggregate_id FROM search.search_index_state WHERE aggregate_type = 'OFFER' AND aggregate_id = @id
            """, new { id = facts.Id }));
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
        Offers.Put(facts);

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
        Offers.Put(offer);
        branches.Put(branch);
        branches.ChangedBy = changeEvent =>
            [new(DocKinds.Branch, changeEvent.AggregateId), new(DocKinds.Offer, offer.Id)];

        await DeliverAsync(Indexer(branches), BranchChanged, branch.Id);

        Assert.Equal(DocKinds.Branch, (await ReadDocumentAsync(branch.Id)).DocKind);
        Assert.Equal(DocKinds.Offer, (await ReadDocumentAsync(offer.Id)).DocKind);
        Assert.Equal((1, 0), (branches.ChangedByCalls, Offers.ChangedByCalls));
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
        Offers.Put(offer);
        Offers.ChangedBy = changeEvent =>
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
        Offers.Put(facts);
        Offers.Stray = stray;

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(Indexer(), OfferChanged, facts.Id));

        Assert.Equal($"The 'OFFER' source returned document {stray.Id}, which wasn't asked for.", refusal.Message);
        Assert.Null(await TryReadDocumentAsync(facts.Id));
    }

    [Fact]
    public async Task An_event_may_change_up_to_the_per_event_limit_and_one_changing_more_fails_its_delivery()
    {
        // CS-42/CS-45: a delivery rewrites its documents in one short transaction; a larger fan-out needs jobs.
        var offers = Enumerable.Range(0, 3).Select(_ => Offer()).ToList();
        foreach (var facts in offers) Offers.Put(facts);
        var indexer = Indexer(new SearchIndexingOptions { MaxDocumentsPerEvent = 2 });
        var keys = offers.Select(facts => new SearchDocumentKey(DocKinds.Offer, facts.Id)).ToList();

        Offers.ChangedBy = _ => [.. keys[..2], keys[0]]; // two documents, one named twice: counted once
        await DeliverAsync(indexer, OfferChanged, offers[0].Id);
        Offers.ChangedBy = _ => keys;

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(indexer, OfferChanged, offers[0].Id));

        Assert.EndsWith("changes 3 search documents, more than Search:Indexing:MaxDocumentsPerEvent (2).",
            refusal.Message);
        Assert.Equal(1L, (await ReadDocumentAsync(offers[1].Id)).DocVersion);
        Assert.Null(await TryReadDocumentAsync(offers[2].Id));
    }

    [Fact]
    public void A_writer_takes_one_source_per_kind_and_names_a_missing_one()
    {
        var duplicate = Assert.Throws<InvalidOperationException>(() =>
            new SearchDocumentWriter([Offers, new TestDocumentSource(DocKinds.Offer)]));
        var missing = Assert.Throws<InvalidOperationException>(() =>
            new SearchDocumentWriter([Offers]).GetSourceFor(DocKinds.Branch));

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
        Assert.Equal((CategoryReindexJob.JobTypeName, "search-index", (Guid?)changeEvent.CorrelationId),
            (job.Type, job.Queue, job.CorrelationId));
        var firstBatch = JsonSerializer.Deserialize<CategoryReindexPayload>(job.Payload, Jobs.PayloadJson)
            ?? throw new InvalidOperationException($"The reindex job has no payload: {job.Payload}");
        Assert.Equal(categoryIds, firstBatch.CategoryIds);
        Assert.Equal(Guid.Empty, firstBatch.AfterId);
        await CancelQueuedSearchJobsAsync();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task A_taxonomy_change_naming_no_categories_fails_the_delivery(string payloadJson)
    {
        // EVT-14: refused here, not later in a reindex job that would fail on every attempt.
        await CancelQueuedSearchJobsAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(Indexer(), TaxonomyEvents.TaxonomyChanged, Guid.Empty, payloadJson));

        Assert.EndsWith("names no categoryIds.", refusal.Message);
        Assert.Empty(await ReadQueuedSearchJobsAsync());
    }

    [Fact]
    public async Task An_outbox_event_reaches_the_indexer_through_its_delivery_job()
    {
        // ARC-04.5 end to end: outbox row → dispatcher → delivery job on search-index → document.
        var eventType = $"Test.OfferChanged.{Guid.NewGuid():N}";
        var offers = new TestDocumentSource(DocKinds.Offer, eventType);
        var facts = Offer();
        offers.Put(facts);
        var indexer = new SearchIndexer(new SearchDocumentWriter([offers]), Scheduler(), new SearchIndexingOptions());
        var eventId = await WriteOutboxEventAsync(eventType, facts.Id);
        var dispatcher = new OutboxDispatcher(DataSource, [indexer], Queues(Jobs.DefaultQueue,
            SearchIndexer.QueueName), Scheduler(), NullLogger<OutboxDispatcher>.Instance);

        for (var cycle = 0; cycle < 100 && !await IsPublishedAsync(eventId); cycle++)
            await dispatcher.DispatchBatchAsync(CancellationToken.None);
        var delivery = new EventDeliveryJob(indexer);
        var hasRun = await CreateRunner().RunNextAsync(
            new Dictionary<string, IJobHandler> { [delivery.JobType] = delivery }, CancellationToken.None);

        Assert.True(hasRun);
        Assert.Equal((1L, (Guid?)eventId), await ReadIndexStateAsync(DocKinds.Offer, facts.Id));
    }

    private static JobQueues Queues(params string[] queues) => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection(queues.Select(queue =>
            KeyValuePair.Create($"{JobQueues.Section}:{queue}", (string?)"1")))
        .Build());

    private async Task<IReadOnlyList<QueuedJob>> ReadQueuedSearchJobsAsync() => await QueryAsync<QueuedJob>("""
        SELECT type, queue, payload::text AS payload, correlation_id AS correlationId FROM platform.jobs
        WHERE type LIKE 'search.%' AND status = 'QUEUED'
        """);

    private async Task<(Guid CategoryId, string Term)> FirstSingleWordCategoryTermAsync() =>
        (await QueryAsync<(Guid, string)>("""
            SELECT category_id, search.normalize_search_text(term) FROM taxonomy.v_public_category_terms
            WHERE locale = 'en' AND term ~ '^[A-Za-z]+$' ORDER BY category_id, term LIMIT 1
            """)).Single();

    private async Task<string> GeohashAsync(GeoPoint point) => (await QueryAsync<string>(
        "SELECT ST_GeoHash(ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326), 7)", point)).Single();

    private async Task<bool> CoversAsync(Guid id, GeoPoint point) => (await QueryAsync<bool>("""
        SELECT ST_Covers(coverage, ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography)
        FROM search.search_documents WHERE id = @id
        """, new { id, point.Lat, point.Lon })).Single();

    private async Task<Guid> WriteOutboxEventAsync(string eventType, Guid aggregateId)
    {
        await InTransactionAsync((connection, transaction) => new OutboxWriter(new UuidV7Generator()).WriteAsync(
            connection, transaction, eventType, "Test", aggregateId, new { }, Guid.CreateVersion7()));
        return (await QueryAsync<Guid>("SELECT id FROM platform.outbox_events WHERE type = @eventType",
            new { eventType })).Single();
    }

    private async Task<bool> IsPublishedAsync(Guid eventId) => (await QueryAsync<bool>(
        "SELECT published_at IS NOT NULL FROM platform.outbox_events WHERE id = @eventId", new { eventId })).Single();

    private sealed record QueuedJob(string Type, string Queue, string Payload, Guid? CorrelationId);
}
