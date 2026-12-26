using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-032 (ID-05.2, D036, DEC-089): what the tests of a business without an owner share. An account is closed by
/// Identity's real deletion job, and its AccountClosed is delivered as the outbox stored it.
/// </summary>
public abstract class OwnerlessBusinessTestBase(PostgresFixture database) : BranchReviewTestBase(database)
{
    protected static readonly SystemClock WorkerClock = new();

    /// <summary>A published shop its OWNER manages, as a claim approval and a publish leave it.</summary>
    private protected async Task<ReadyBranch> ManagedShopAsync(ProviderApiTestHost host)
    {
        var shop = await PublishedShopAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_status = 'MANAGED', verified_at = now() - interval '9 days'
            WHERE id = @id
            """, shop.BusinessId);
        return shop;
    }

    /// <summary>The account deleted by Identity's job, and every Provider consumer of its AccountClosed run.</summary>
    protected async Task LeaveAsync(Guid userId)
    {
        var closed = await CloseAccountAsync(userId);
        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), closed);
        await DeliverAsync(Consumer(), closed);
    }

    /// <summary>Identity's deletion job (ST-015) for the user; the AccountClosed it stored.</summary>
    protected async Task<IntegrationEvent> CloseAccountAsync(Guid userId)
    {
        var requestId = Guid.CreateVersion7();
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO identity.deletion_requests (id, user_id, kind, scheduled_for)
                VALUES (@requestId, @userId, 'ACCOUNT_DELETION', now() + interval '30 days')
                """, new { requestId, userId });
            await using var transaction = await connection.BeginTransactionAsync();
            var ids = new UuidV7Generator();
            await new DeletionRequestProcessor(WorkerClock, new DataExportOptions(), new JobScheduler(ids, WorkerClock),
                new OutboxWriter(ids), TestAudit.Log, new DataFileBuilder([]), WorkerSettings.Encryptor)
                .HandleAsync(new JobExecution(Guid.CreateVersion7(),
                    DeletionRequestProcessor.JobTypeName,
                    JsonSerializer.Serialize(new DeletionRequestJobPayload(requestId), JsonSerializerOptions.Web), 1,
                    null, connection, transaction), CancellationToken.None);
            await transaction.CommitAsync();
        }
        return await StoredEventAsync(IdentityEvents.AccountClosed, userId);
    }

    protected static OwnerlessBusinesses Consumer() => new(new UuidV7Generator(), WorkerClock, TestAudit.Log,
        new OutboxWriter(new UuidV7Generator()), new ProviderRoles());

    protected static StaffRolesOfOwnerlessBusiness RoleConsumer() => new(TestAudit.Log);

    /// <summary>The newest event of the type about the aggregate, as the outbox holds it.</summary>
    protected async Task<IntegrationEvent> StoredEventAsync(string type, Guid aggregateId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var stored = await connection.QuerySingleAsync<StoredEvent>("""
            SELECT id, type, version, aggregate_type AS aggregateType, aggregate_id AS aggregateId,
                   occurred_at AS occurredAt, correlation_id AS correlationId, actor_user_id AS actorUserId,
                   payload::text AS payloadJson
            FROM platform.outbox_events WHERE type = @type AND aggregate_id = @aggregateId
            ORDER BY occurred_at DESC, id DESC LIMIT 1
            """, new { type, aggregateId });
        return new IntegrationEvent(stored.Id, stored.Type, stored.Version, stored.AggregateType, stored.AggregateId,
            stored.OccurredAt, stored.CorrelationId, CausationId: null, stored.ActorUserId, stored.PayloadJson);
    }

    protected Task<int> UnmanagedEventsAsync(Guid businessId) => ScalarAsync<int>("""
        SELECT count(*)::int FROM platform.outbox_events
        WHERE type = 'BusinessManagementChanged' AND aggregate_id = @id
        """, businessId);

    protected async Task DeliverAsync(IEventConsumer consumer, IntegrationEvent delivered)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(delivered, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>"verification management publication operational" of the business.</summary>
    protected Task<string> StateAsync(Guid businessId) => ScalarAsync<string>("""
        SELECT concat_ws(' ', verification_status, management_status, publication_status, operational_status)
        FROM provider.businesses WHERE id = @id
        """, businessId);

    /// <summary>A claim row in this state, as another claimant's or an earlier approval leaves it.</summary>
    protected async Task<Guid> ClaimRowAsync(Guid businessId, Guid claimantId, string status)
    {
        var id = Guid.CreateVersion7();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.claims
              (id, business_id, claimant_user_id, claim_type, relationship, status, decided_at)
            VALUES (@id, @businessId, @claimantId, 'CLAIM_EXISTING', 'OWNER', @status, now())
            """, new { id, businessId, claimantId, status });
        return id;
    }

    /// <summary>A public branch as a guest reads it (API-21.1).</summary>
    private protected static async Task<JsonElement> PublicProfileAsync(ProviderApiTestHost host, Guid branchId)
    {
        var response = await host.Auth.Client.GetAsync($"/v1/branches/{branchId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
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
        public Guid? ActorUserId { get; init; }
        public string PayloadJson { get; init; } = "";
    }
}
