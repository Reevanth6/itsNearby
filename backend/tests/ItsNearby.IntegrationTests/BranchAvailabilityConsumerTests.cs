using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4b (design §17.4, architect review §20): a changed branch's <c>search.branch_availability</c> row is
/// rewritten when its <c>BranchUpdated</c> arrives, so a newly published branch passes the open-now filter before
/// the daily refresh. The consumer and the indexer run on the same queue in either order, or at once: the document
/// ends with the row's values every time (CS-45, CS-46, CS-48). ST-053 slice a2 (design §14, architect F1): a live
/// status (EVT-11) and a business's operational status (EVT-13) rewrite the rows too.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchAvailabilityConsumerTests(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    private readonly TestClock clock = new();

    [Fact]
    public async Task A_published_branchs_row_is_written_for_the_whole_period_when_its_update_arrives()
    {
        // Before this, the indexer's placeholder ran out at once, so the branch was never open (design §12).
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await AddServiceHoursAsync(published.BranchId);

        await DeliverAsync(Consumer(), published.BranchId);

        var row = await RowAsync(published.BranchId);
        var periodsUntil = clock.UtcNow.AddDays(new BranchAvailabilityOptions().PeriodDays);
        // Postgres keeps microseconds, so the stored time may differ from the clock's ticks by under one.
        Assert.InRange(row.PeriodsUntil, periodsUntil.AddMilliseconds(-1), periodsUntil.AddMilliseconds(1));
        Assert.NotNull(row.HoursPatternId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_document_ends_with_the_rows_hours_whichever_of_the_two_runs_first(bool isIndexerFirst)
    {
        // The indexer copies the row's values into the document; the consumer updates documents already written.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await AddServiceHoursAsync(published.BranchId);
        IEventConsumer[] consumers = isIndexerFirst ? [Indexer(), Consumer()] : [Consumer(), Indexer()];

        foreach (var consumer in consumers) await DeliverAsync(consumer, published.BranchId);

        var row = await RowAsync(published.BranchId);
        Assert.NotNull(row.HoursPatternId);
        Assert.Equal(row.HoursPatternId, await DocumentPatternAsync(published.BranchId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task One_waits_for_the_other_and_the_document_ends_with_the_rows_hours(bool isIndexerFirst)
    {
        // CS-48: the first holds the row (FOR SHARE or FOR UPDATE) in an open transaction; the second must wait on it,
        // then see what the first committed. The lock order is the same for both: availability row, then documents.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await AddServiceHoursAsync(published.BranchId);
        var (first, second) = isIndexerFirst
            ? ((IEventConsumer)Indexer(), (IEventConsumer)Consumer())
            : (Consumer(), Indexer());
        await using var firstConnection = await Database.DataSource.OpenConnectionAsync();
        await using var firstTransaction = await firstConnection.BeginTransactionAsync();
        await first.HandleAsync(Delivery(published.BranchId, firstConnection, firstTransaction),
            CancellationToken.None);

        var waiting = Task.Run(() => DeliverAsync(second, published.BranchId));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, firstConnection.ProcessID));
        await firstTransaction.CommitAsync();
        await waiting;

        var row = await RowAsync(published.BranchId);
        Assert.NotNull(row.HoursPatternId);
        Assert.Equal(row.HoursPatternId, await DocumentPatternAsync(published.BranchId));
    }

    [Fact]
    public async Task A_live_status_set_or_cleared_rewrites_its_branchs_row()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await SetManagementAsync(published.BusinessId, "MANAGED"); // D037: a status shows for a managed business
        await DeliverAsync(Consumer(), published.BranchId);
        Assert.Null((await RowAsync(published.BranchId)).LiveAvailableUntil);

        await SetLiveStatusAsync(published.BranchId, "AVAILABLE", setMinutesAgo: 0, endsInMinutes: 60);
        await DeliverAsync(Consumer(), published.BranchId, ProviderEvents.LiveStatusChanged);
        var set = (await RowAsync(published.BranchId)).LiveAvailableUntil;
        await ExecuteAsync("DELETE FROM provider.branch_live_status WHERE branch_id = @id", published.BranchId);
        await DeliverAsync(Consumer(), published.BranchId, ProviderEvents.LiveStatusChanged);

        Assert.NotNull(set);
        Assert.Null((await RowAsync(published.BranchId)).LiveAvailableUntil);
    }

    [Fact]
    public async Task A_businesss_operational_status_rewrites_its_public_branchs_rows()
    {
        // EVT-13's aggregate is the business; a closed business's branch has no pattern, so it is never open.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await AddServiceHoursAsync(published.BranchId);
        await DeliverAsync(Consumer(), published.BranchId);
        Assert.NotNull((await RowAsync(published.BranchId)).HoursPatternId);

        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED' WHERE id = @id",
            published.BusinessId);
        await DeliverAsync(Consumer(), published.BusinessId, ProviderEvents.BusinessOperationalStatusChanged);

        Assert.Null((await RowAsync(published.BranchId)).HoursPatternId);
    }

    private BranchAvailabilityConsumer Consumer() => new(
        new BranchAvailabilityWriter(new BranchAvailabilityReader(), new BranchAvailabilityOptions()), clock);

    private SearchIndexer Indexer() => new(
        new SearchDocumentWriter([new BranchDocumentSource(new BranchPlaces(new SearchCoverageOptions()))]),
        new JobScheduler(new UuidV7Generator(), clock), new SearchIndexingOptions());

    private static EventDelivery Delivery(Guid aggregateId, NpgsqlConnection connection,
        NpgsqlTransaction transaction, string eventType = ProviderEvents.BranchUpdated) =>
        new(new IntegrationEvent(Guid.CreateVersion7(), eventType, 1, ProviderEvents.Module,
            aggregateId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null, ActorUserId: null, "{}"),
            connection, transaction);

    private async Task DeliverAsync(IEventConsumer consumer, Guid aggregateId,
        string eventType = ProviderEvents.BranchUpdated)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(Delivery(aggregateId, connection, transaction, eventType), CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>A home-visit week, 09:00 to 21:00 every day (01 §4.6 SERVICE hours).</summary>
    private Task AddServiceHoursAsync(Guid branchId) => ExecuteAsync("""
        INSERT INTO provider.branch_hours (id, branch_id, schedule_kind, day_of_week, opens_at, closes_at)
        SELECT gen_random_uuid(), @id, 'SERVICE', day, '09:00', '21:00' FROM generate_series(1, 7) AS day
        """, branchId);

    private async Task<AvailabilityRow> RowAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<AvailabilityRow>("""
            SELECT periods_until AS periodsUntil, hours_pattern_id AS hoursPatternId,
                   live_available_until AS liveAvailableUntil
            FROM search.branch_availability WHERE branch_id = @branchId
            """, new { branchId });
    }

    private Task<int?> DocumentPatternAsync(Guid branchId) => ScalarAsync<int?>(
        "SELECT hours_pattern_id FROM search.search_documents WHERE id = @id", branchId);

    private sealed record AvailabilityRow
    {
        public DateTimeOffset PeriodsUntil { get; init; }
        public int? HoursPatternId { get; init; }
        public DateTimeOffset? LiveAvailableUntil { get; init; }
    }
}
