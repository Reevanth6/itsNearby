using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0 (architect §18 F2, 03 §5 EVT-09): the <c>BranchUpdated</c> an API-40.4 PATCH writes, naming only
/// <c>business</c>, is taken by the existing consumers as it is stored: the search indexer rebuilds the branch's
/// document from the business's new text, and the web refresh queues the branch's page.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessChangeConsumerTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private const string NewDescription = "Bridal lehenga alterations";

    [Fact]
    public async Task A_business_change_rebuilds_the_branch_s_search_document()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await DeliverAsync(Indexer(), new IntegrationEvent(Guid.CreateVersion7(), "BranchUpdated", 1, "Branch",
            ready.BranchId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null, ActorUserId: null, "{}"));
        var before = await DocumentAsync(ready.BranchId);

        var stored = await ChangeDescriptionAsync(host, ready);
        await DeliverAsync(Indexer(), stored);

        var after = await DocumentAsync(ready.BranchId);
        Assert.True(after.SourceVersion > before.SourceVersion);
        Assert.Contains("lehenga", after.TsvText);
        Assert.DoesNotContain("lehenga", before.TsvText);
    }

    [Fact]
    public async Task A_business_change_queues_the_branch_s_page_refresh()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        await DeliverAsync(new WebRevalidationConsumer(new JobScheduler(new UuidV7Generator(), new TestClock())),
            await ChangeDescriptionAsync(host, ready));

        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT count(*)::int FROM platform.jobs WHERE type = 'provider.web-revalidate'
              AND payload ->> 'branchId' = @id::text
            """, ready.BranchId));
    }

    /// <summary>The owner's PATCH, and the one <c>BranchUpdated[business]</c> it stored for the branch.</summary>
    private async Task<IntegrationEvent> ChangeDescriptionAsync(ProviderApiTestHost host, ReadyBranch ready)
    {
        await OkAsync(await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{ready.BusinessId}",
            ready.Owner.Token, new { description = NewDescription },
            IfMatch(await BusinessVersionAsync(ready.BusinessId))));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var stored = await connection.QuerySingleAsync<StoredEvent>("""
            SELECT id, type, version, aggregate_type AS aggregateType, aggregate_id AS aggregateId,
                   occurred_at AS occurredAt, correlation_id AS correlationId, payload::text AS payloadJson
            FROM platform.outbox_events
            WHERE type = 'BranchUpdated' AND aggregate_id = @branchId
              AND payload -> 'changedFields' = '["business"]'::jsonb
            """, new { branchId = ready.BranchId });
        return new IntegrationEvent(stored.Id, stored.Type, stored.Version, stored.AggregateType, stored.AggregateId,
            stored.OccurredAt, stored.CorrelationId, CausationId: null, ActorUserId: null, stored.PayloadJson);
    }

    private static SearchIndexer Indexer() =>
        new(new SearchDocumentWriter([new BranchDocumentSource(new BranchPlaces(new SearchCoverageOptions()))]),
            new JobScheduler(new UuidV7Generator(), new TestClock()), new SearchIndexingOptions());

    /// <summary>Delivers the stored event in a transaction of its own, as its delivery job does.</summary>
    private async Task DeliverAsync(IEventConsumer consumer, IntegrationEvent stored)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(stored, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<IndexedDocument> DocumentAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<IndexedDocument>(
            "SELECT tsv::text AS tsvText, source_version AS sourceVersion FROM search.search_documents WHERE id = @id",
            new { id = branchId });
    }

    private sealed record StoredEvent
    {
        public Guid Id { get; init; }
        public string Type { get; init; } = "";
        public short Version { get; init; }
        public string AggregateType { get; init; } = "";
        public Guid AggregateId { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
        public Guid CorrelationId { get; init; }
        public string PayloadJson { get; init; } = "";
    }

    private sealed record IndexedDocument
    {
        public string TsvText { get; init; } = "";
        public long SourceVersion { get; init; }
    }
}
