using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the OFFER search document tests share (ST-060 slice 3): the indexer and the branch offer reindex job wired as
/// the worker wires them, event delivery as Provider and Catalog send events, and reads of the documents, their index
/// state and the reindex rows.
/// </summary>
public abstract class OfferIndexingTestBase(PostgresFixture database) : OfferApiTestBase(database)
{
    private protected static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private protected TestClock Clock { get; } = new();

    /// <summary>
    /// A published fan on a public branch, its document written; at a storefront point when given one.
    /// </summary>
    private protected async Task<(OfferBranch Branch, Guid OfferId)> IndexedFanAsync(ProviderApiTestHost host,
        (double Lat, double Lon)? storefront = null)
    {
        var branch = await PublicBranchAsync(host);
        if (storefront is { } point)
            await ExecuteAsync("""
                UPDATE provider.branches SET location_type = 'STOREFRONT',
                  public_point = ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography
                WHERE id = @id
                """, new { id = branch.BranchId, lat = point.Lat, lon = point.Lon });
        var fan = await FanAsync(branch.BranchId);
        fan["publish"] = true;
        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token, fan));
        await DeliverOfferEventAsync(offerId);
        return (branch, offerId);
    }

    private protected static object BranchUpdated(OfferBranch branch, string field, string? otherField = null,
        string status = "PUBLISHED") =>
        new BranchUpdatedPayload(branch.BranchId, branch.BusinessId,
            otherField is null ? [field] : [field, otherField], status, 2);

    private protected BranchOfferReindexRequests Requests(SearchIndexingOptions options) =>
        new(new JobScheduler(new UuidV7Generator(), Clock), options);

    private protected OfferDocumentSource OfferSource(SearchIndexingOptions? options = null) =>
        new(Places(), Requests(options ?? new SearchIndexingOptions()));

    private protected static BranchPlaces Places() => new(new SearchCoverageOptions());

    private protected static SearchDocumentWriter Writer(OfferDocumentSource offers) =>
        new([new BranchDocumentSource(Places()), offers]);

    private protected SearchIndexer Indexer()
    {
        var offers = OfferSource();
        return new SearchIndexer(Writer(offers), new JobScheduler(new UuidV7Generator(), Clock),
            new SearchIndexingOptions());
    }

    /// <summary>
    /// The offer's latest OfferingChanged, as the API wrote it, delivered in a transaction of its own.
    /// </summary>
    private protected async Task DeliverOfferEventAsync(Guid offerId)
    {
        var payload = await ScalarAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = 'OfferingChanged' AND aggregate_id = @offerId ORDER BY id DESC LIMIT 1
            """, new { offerId });
        await DeliverAsync(CatalogEvents.OfferingChanged, offerId, payloadJson: payload);
    }

    private protected async Task DeliverAsync(string eventType, Guid aggregateId, object? payload = null,
        string? payloadJson = null)
    {
        var changeEvent = new IntegrationEvent(Guid.CreateVersion7(), eventType, 1, "Test", aggregateId,
            DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null, ActorUserId: null,
            payloadJson ?? JsonSerializer.Serialize(payload ?? new { }, WebJson));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await Indexer().HandleAsync(new EventDelivery(changeEvent, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>Runs the queued branch offer reindex jobs until none is due, and checks every one succeeded.</summary>
    private protected async Task<int> RunReindexJobsAsync(int batchSize = 200)
    {
        var options = new SearchIndexingOptions { BatchSize = batchSize };
        var offers = OfferSource(options);
        IJobHandler job = new BranchOffersReindexJob(Writer(offers), offers,
            new JobScheduler(new UuidV7Generator(), Clock), options);
        var runner = new JobRunner(SearchIndexer.QueueName, Database.DataSource, [], Clock, new UuidV7Generator(),
            new JobMetrics(TestMeters.Factory, []), NullLogger<JobRunner>.Instance);
        var handlers = new Dictionary<string, IJobHandler> { [job.JobType] = job };
        var jobsRun = 0;
        while (jobsRun < 20 && await runner.RunNextAsync(handlers, CancellationToken.None)) jobsRun++;

        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT count(*)::int FROM platform.jobs
            WHERE type = 'search.reindex-branch-offers' AND status NOT IN ('SUCCEEDED', 'CANCELLED')
            """));
        return jobsRun;
    }

    private protected async Task<List<BranchOffersReindexPayload>> ReindexJobsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var payloads = await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.jobs
            WHERE type = 'search.reindex-branch-offers' AND payload ->> 'branchId' = @branchId ORDER BY id
            """, new { branchId = branchId.ToString() });
        return payloads.Select(payload => JsonSerializer.Deserialize<BranchOffersReindexPayload>(payload, WebJson)!)
            .ToList();
    }

    private protected async Task<(long Requested, long? Running)> GenerationAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(long, long?)>("""
            SELECT requested_generation, running_generation FROM search.branch_offer_reindex WHERE branch_id = @branchId
            """, new { branchId });
    }

    private protected async Task<List<Guid>> IndexedOfferIdsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid>("""
            SELECT id FROM search.search_documents WHERE branch_id = @branchId AND doc_kind = 'OFFER' ORDER BY id
            """, new { branchId })).ToList();
    }

    private protected Task<long> VersionSumAsync(Guid offerId) => ScalarAsync<long>("""
        SELECT version::bigint + branch_version + business_version FROM catalog.v_public_offers
        WHERE offer_id = @offerId
        """, new { offerId });

    private protected async Task InTransactionAsync(Func<IndexingTransaction, Task> work)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await work(new IndexingTransaction(connection, transaction));
        await transaction.CommitAsync();
    }

    private protected async Task<OfferDocument> DocumentAsync(Guid id) =>
        await TryReadDocumentAsync(id) ?? throw new InvalidOperationException($"Document {id} isn't stored.");

    private protected async Task<OfferDocument?> TryReadDocumentAsync(Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<OfferDocument>("""
            SELECT doc_kind AS docKind, branch_id AS branchId, business_id AS businessId, category_ids AS categoryIds,
                   location_type AS locationType, ST_Y(public_point::geometry) AS latitude, title,
                   identity_key AS identityKey, tsv::text AS tsvText, price_type AS priceType,
                   price_amount AS priceAmount, price_max_amount AS priceMaxAmount, price_unit AS priceUnit,
                   price_unit_kn AS priceUnitKn, price_min_hours AS priceMinHours,
                   price_confirmed_at AS priceConfirmedAt, stock_status AS stockStatus,
                   stock_confirmed_at AS stockConfirmedAt, is_verified_provider AS isVerifiedProvider,
                   operational_status AS operationalStatus, is_searchable AS isSearchable,
                   source_version AS sourceVersion
            FROM search.search_documents WHERE id = @id
            """, new { id });
    }

    private protected static Guid OfferId(JsonElement offer) => offer.GetProperty("id").GetGuid();

    private protected sealed record OfferDocument
    {
        public required string DocKind { get; init; }
        public Guid BranchId { get; init; }
        public Guid BusinessId { get; init; }
        public required Guid[] CategoryIds { get; init; }
        public required string LocationType { get; init; }
        public double? Latitude { get; init; }
        public required string Title { get; init; }
        public string? IdentityKey { get; init; }
        public required string TsvText { get; init; }
        public string? PriceType { get; init; }
        public decimal? PriceAmount { get; init; }
        public decimal? PriceMaxAmount { get; init; }
        public string? PriceUnit { get; init; }
        public string? PriceUnitKn { get; init; }
        public short? PriceMinHours { get; init; }
        public DateTime? PriceConfirmedAt { get; init; }
        public string? StockStatus { get; init; }
        public DateTime? StockConfirmedAt { get; init; }
        public bool IsVerifiedProvider { get; init; }
        public required string OperationalStatus { get; init; }
        public bool IsSearchable { get; init; }
        public long SourceVersion { get; init; }
    }
}

