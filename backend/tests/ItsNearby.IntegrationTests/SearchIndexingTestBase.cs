using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the ST-030 search indexing tests share (07 SD-1..7, DEC-018): a test-only offer source with fresh ids per
/// test (branch and offer sources come with ST-051 and ST-060), the indexer and its jobs over it, and readers for the
/// search tables. The tests are in the Postgres collection, so they run one at a time.
/// </summary>
public abstract class SearchIndexingTestBase(PostgresFixture database)
{
    protected const string OfferChanged = "Test.OfferChanged";
    protected const string BranchChanged = "Test.BranchChanged";

    /// <summary>Where a test document is unless the test moves it.</summary>
    protected static readonly GeoPoint BengaluruCentre = new(12.9716, 77.5946);

    protected static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private const string CancelQueuedSearchJobsSql = """
        UPDATE platform.jobs SET status = 'CANCELLED'
        WHERE type LIKE 'search.%' AND status IN ('QUEUED', 'RUNNING');
        """;

    private readonly TestClock _clock = new();

    protected TestDocumentSource Offers { get; } = new(DocKinds.Offer, OfferChanged);

    protected NpgsqlDataSource DataSource => database.DataSource;

    protected static SearchDocumentFacts Offer(Guid? id = null) => new()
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

    protected SearchIndexer Indexer(params TestDocumentSource[] otherSources) =>
        new(new SearchDocumentWriter([Offers, .. otherSources]), Scheduler(), new SearchIndexingOptions());

    protected SearchIndexer Indexer(SearchIndexingOptions options) =>
        new(new SearchDocumentWriter([Offers]), Scheduler(), options);

    protected JobScheduler Scheduler() => new(new UuidV7Generator(), _clock);

    protected JobRunner CreateRunner() => new(SearchIndexer.QueueName, database.DataSource, [], _clock,
        new UuidV7Generator(), new JobMetrics(TestMeters.Factory, []), NullLogger<JobRunner>.Instance);

    protected static EventDelivery Delivery(string eventType, Guid aggregateId, NpgsqlConnection connection,
        NpgsqlTransaction transaction, string payloadJson = "{}") =>
        new(new IntegrationEvent(Guid.CreateVersion7(), eventType, 1, "Test", aggregateId, DateTimeOffset.UtcNow,
            Guid.CreateVersion7(), CausationId: null, ActorUserId: null, payloadJson), connection, transaction);

    /// <summary>Delivers an event to the indexer in a transaction of its own and commits it.</summary>
    protected async Task<IntegrationEvent> DeliverAsync(SearchIndexer indexer, string eventType, Guid aggregateId,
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
    protected async Task<int> RunSearchJobsAsync(int batchSize)
    {
        var writer = new SearchDocumentWriter([Offers]);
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

    protected Task EnqueueAsync(NewJob job) => InTransactionAsync((connection, transaction) =>
        Scheduler().EnqueueAsync(connection, transaction, job, CancellationToken.None));

    /// <summary>Earlier tests' search jobs must not run in this one.</summary>
    protected Task CancelQueuedSearchJobsAsync() => ExecuteAsync(CancelQueuedSearchJobsSql);

    /// <summary>For a test that reads every document of a kind: no other test may rely on its documents.</summary>
    protected Task ResetSearchTablesAsync() => ExecuteAsync(CancelQueuedSearchJobsSql + """

        DELETE FROM search.search_documents;
        DELETE FROM search.search_index_state;
        """);

    protected async Task<StoredDocument> ReadDocumentAsync(Guid id) =>
        await TryReadDocumentAsync(id) ?? throw new InvalidOperationException($"Document {id} isn't stored.");

    protected async Task<StoredDocument?> TryReadDocumentAsync(Guid id) =>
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
    protected async Task<Dictionary<string, string>> ReadTextWeightsAsync(Guid id) =>
        (await QueryAsync<(string Word, string Weights)>("""
            SELECT word.lexeme,
                   (SELECT string_agg(DISTINCT weight, '' ORDER BY weight) FROM unnest(word.weights) AS weight)
            FROM search.search_documents, unnest(tsv) AS word WHERE id = @id
            """, new { id })).ToDictionary(word => word.Word, word => word.Weights);

    protected async Task<(long SourceVersion, Guid? LastEventId)> ReadIndexStateAsync(string docKind, Guid id) =>
        (await QueryAsync<(long, Guid?)>("""
            SELECT source_version, last_event_id FROM search.search_index_state
            WHERE aggregate_type = @docKind AND aggregate_id = @id
            """, new { docKind, id })).Single();

    protected async Task<IReadOnlyList<Guid>> ReadDocumentIdsAsync(string docKind) => await QueryAsync<Guid>(
        "SELECT id FROM search.search_documents WHERE doc_kind = @docKind ORDER BY id", new { docKind });

    protected async Task InTransactionAsync(Func<NpgsqlConnection, NpgsqlTransaction, Task> work)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await work(connection, transaction);
        await transaction.CommitAsync();
    }

    protected async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    protected async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    protected sealed record StoredDocument(string DocKind, string RegionCode, string LocationType, double? Latitude,
        double? Longitude, bool HasCoverage, float? CoverageAreaKm2, string? Geohash6, string? Geohash7, string Title,
        string TrigramText, string? PriceType, decimal? PriceAmount, DateTime? PriceConfirmedAt, string? StockStatus,
        decimal? RatingAvg, int ReviewCount, bool IsVerifiedProvider, bool IsSearchable, long SourceVersion,
        long DocVersion);
}
