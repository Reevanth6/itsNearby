using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Security review ST-050 S-10 and S-11: a claim made between the deletion request and the account's closing is
/// withdrawn on AccountClosed (EVT-04), and a claim evidence file no claim holds is deleted after 30 days (DEC-036)
/// or when its owner's account closes, never while a claim attaches it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DeletionGapTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions OutboxJson = new(JsonSerializerDefaults.Web);

    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    public async Task DisposeAsync()
    {
        await DeleteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    [Fact]
    public async Task A_claim_made_after_the_deletion_request_is_withdrawn_when_the_account_closes()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant);
        var userId = await ClaimantOfAsync(claimId);
        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log),
            UserEvent(IdentityEvents.AccountDeletionRequested, userId));
        var late = await ClaimOfAsync(host, claimant); // the token still works until the account closes

        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log),
            UserEvent(IdentityEvents.AccountClosed, userId));

        Assert.Equal("WITHDRAWN", await StatusOfAsync(claimId));
        Assert.Equal("WITHDRAWN", await StatusOfAsync(late));
    }

    [Fact]
    public async Task A_deletion_request_deletes_the_users_address_look_up_counts()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("INSERT INTO provider.geocode_request_counts (user_id, day, requests) "
            + "VALUES (@userId, current_date, 3), (@otherUserId, current_date, 1)", new { userId, otherUserId });

        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log),
            UserEvent(IdentityEvents.AccountDeletionRequested, userId));

        // Delete and return what is left for both users: the rows are gone before the assertion, even if it fails.
        var counted = (await connection.QueryAsync<Guid>(
            "DELETE FROM provider.geocode_request_counts WHERE user_id = ANY(@users) RETURNING user_id",
            new { users = new[] { userId, otherUserId } })).ToList();
        Assert.Equal([otherUserId], counted);
    }

    [Fact]
    public async Task An_unheld_evidence_file_is_deleted_after_30_days_and_a_held_one_is_kept()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant);
        var held = await UploadAsync(host, claimant);
        var unheld = await UploadAsync(host, claimant);
        var young = await UploadAsync(host, claimant);
        Assert.Equal(HttpStatusCode.Created, (await AttachAsync(host, claimant, claimId, held)).StatusCode);
        await AgeAsync([held, unheld], TimeSpan.FromDays(31));

        await RunCleanupAsync();

        Assert.Equal([unheld], await DeletedAsync([held, unheld, young]));
        Assert.Equal([unheld], await QueuedDeletionsAsync());
    }

    [Fact]
    public async Task A_closed_account_loses_every_unheld_evidence_file_at_once()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant);
        var held = await UploadAsync(host, claimant);
        var unheld = await UploadAsync(host, claimant);
        var someoneElses = await UploadAsync(host, await host.SignInAsync());
        Assert.Equal(HttpStatusCode.Created, (await AttachAsync(host, claimant, claimId, held)).StatusCode);
        var closed = UserEvent(IdentityEvents.AccountClosed, await ClaimantOfAsync(claimId));

        await DeliverAsync(new ClosedAccountEvidence(Unheld()), closed);
        await DeliverAsync(new ClosedAccountEvidence(Unheld()), closed);

        Assert.Equal([unheld], await DeletedAsync([held, unheld, someoneElses]));
        Assert.Equal([unheld], await QueuedDeletionsAsync());
    }

    [Fact]
    public async Task The_sweep_reaches_every_owner_past_a_page_of_owners_whose_files_are_all_held()
    {
        await using var host = new ProviderApiTestHost(database);
        var holder = await host.SignInAsync();
        var held = await UploadAsync(host, holder);
        Assert.Equal(HttpStatusCode.Created,
            (await AttachAsync(host, holder, await ClaimOfAsync(host, holder), held)).StatusCode);
        var unheld = await UploadAsync(host, await host.SignInAsync());
        await AgeAsync([held, unheld], TimeSpan.FromDays(31));

        await RunCleanupAsync(ownersPerPage: 1);

        Assert.Equal([unheld], await DeletedAsync([held, unheld]));
    }

    [Fact]
    public async Task A_closed_account_without_evidence_files_queues_no_deletion()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimId = await ClaimOfAsync(host, await host.SignInAsync());

        await DeliverAsync(new ClosedAccountEvidence(Unheld()),
            UserEvent(IdentityEvents.AccountClosed, await ClaimantOfAsync(claimId)));

        Assert.Empty(await QueuedDeletionsAsync());
    }

    [Fact]
    public async Task A_closed_account_event_without_a_user_is_refused()
    {
        await using var host = new ProviderApiTestHost(database);
        var empty = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountClosed, 1, "User",
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, null, "null");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(new ClosedAccountEvidence(Unheld()), empty));
    }

    [Fact]
    public async Task An_attach_and_the_cleanup_at_once_never_leave_an_attached_file_deleted()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant);
        var file = await UploadAsync(host, claimant);
        await AgeAsync([file], TimeSpan.FromDays(31));
        var userId = await ClaimantOfAsync(claimId);
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT pg_advisory_xact_lock(@lockKind, hashtext(@userId::text))",
            new { lockKind = ProviderLocks.ClaimantClaims, userId }, held);

        // CS-48: both wait on the claimant lock, so they really overlap; then one goes first.
        var attach = AttachAsync(host, claimant, claimId, file);
        var cleanup = RunCleanupAsync();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, gate.ProcessID, waiting: 2));
        await held.RollbackAsync();
        var attached = (await attach).StatusCode == HttpStatusCode.Created;
        await cleanup;

        Assert.Equal(attached ? [] : [file], await DeletedAsync([file]));
    }

    [Fact]
    public void The_worker_sweeps_daily_and_refuses_a_zero_age()
    {
        var services = new ServiceCollection().AddSingleton<JobScheduler>()
            .AddSingleton<IIdGenerator, UuidV7Generator>().AddSingleton<IClock, SystemClock>()
            .AddSingleton<IObjectStorage>(new FakeObjectStorage()).AddSingleton(TestAudit.Log)
            .AddSingleton<OutboxWriter>();
        ProviderModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        // OwnerlessBusinesses asks Identity who still owns a business (BUG-032).
        IdentityModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        MediaModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        var provider = services.BuildServiceProvider();
        var zero = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Media:UnheldEvidenceDays"] = "0" }).Build();

        Assert.Contains(provider.GetServices<RecurringJob>(), job => job == UnheldEvidenceCleanup.Schedule);
        Assert.Contains(provider.GetServices<IEventConsumer>(),
            consumer => (consumer.ConsumerName, consumer.Queue) == (ClosedAccountEvidence.Name, Jobs.DefaultQueue));
        Assert.Contains(provider.GetRequiredService<ClaimantDeletion>().EventTypes, type =>
            type == IdentityEvents.AccountClosed);
        Assert.Throws<InvalidOperationException>(() => MediaOptions.From(zero));
    }

    private static readonly JobScheduler Scheduler = new(new UuidV7Generator(), new SystemClock());

    private static UnheldEvidence Unheld() => new(new ClaimEvidenceHolds(), Scheduler);

    /// <summary>The daily sweep, then each owner job it queued, each in its own transaction, as the worker runs them.
    /// </summary>
    private async Task RunCleanupAsync(int ownersPerPage = UnheldEvidenceCleanup.OwnersPerPage)
    {
        await RunJobAsync(new UnheldEvidenceCleanup(Scheduler, new SystemClock(), new MediaOptions(), ownersPerPage),
            "{}");
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var queued = (await connection.QueryAsync<(Guid Id, string Payload)>(
            "DELETE FROM platform.jobs WHERE type = @type RETURNING id, payload::text",
            new { type = UnheldEvidenceOwnerJob.JobTypeName })).ToList();
        foreach (var ownerJob in queued)
            await RunJobAsync(new UnheldEvidenceOwnerJob(Unheld()), ownerJob.Payload);
    }

    private async Task RunJobAsync(IJobHandler handler, string payload)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await handler.HandleAsync(new JobExecution(Guid.CreateVersion7(), handler.JobType, payload, 1, null,
            connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task DeliverAsync(IEventConsumer consumer, IntegrationEvent delivered)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(delivered, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private static IntegrationEvent UserEvent(string type, Guid userId) => new(Guid.CreateVersion7(), type, 1, "User",
        userId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, userId,
        JsonSerializer.Serialize(new AccountClosedPayload(userId, Guid.CreateVersion7()), OutboxJson));

    private async Task<Guid> UploadAsync(ProviderApiTestHost host, string accessToken) =>
        Guid.Parse(await EvidenceFiles.UploadAsync(host, database, accessToken, "application/pdf"));

    private static Task<HttpResponseMessage> AttachAsync(ProviderApiTestHost host, string claimant, string claimId,
        Guid mediaId) =>
        host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType = "UTILITY_BILL", mediaAssetId = mediaId, reference = (string?)null });

    // A hex suffix can hold a run of digits, which DEC-032 refuses in a name as a phone number.
    private static string LettersOnly(Guid id) =>
        string.Concat(id.ToString("N").Select(character => (char)('a' + Convert.ToInt32(character.ToString(), 16))));

    private static async Task<string> ClaimOfAsync(ProviderApiTestHost host, string claimant)
    {
        var draft = await host.CreateDraftAsync(claimant, $"Meera Tailoring {LettersOnly(Guid.NewGuid())}");
        var created = await host.ClaimAsync(claimant, draft, "NEW_BUSINESS_VERIFICATION");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString()!;
    }

    private async Task AgeAsync(Guid[] mediaIds, TimeSpan age)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE media.media_assets SET created_at = now() - @age WHERE id = ANY(@mediaIds)",
            new { mediaIds, age });
    }

    private async Task<List<Guid>> DeletedAsync(Guid[] mediaIds)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid>(
            "SELECT id FROM media.media_assets WHERE id = ANY(@mediaIds) AND deleted_at IS NOT NULL ORDER BY id",
            new { mediaIds })).ToList();
    }

    private async Task<List<Guid>> QueuedDeletionsAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid>(
            "SELECT (payload->>'mediaAssetId')::uuid FROM platform.jobs WHERE type = @type",
            new { type = MediaObjectDeletionJob.JobTypeName })).ToList();
    }

    private async Task<Guid> ClaimantOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT claimant_user_id FROM provider.claims WHERE id = @id", new { id = Guid.Parse(claimId) });
    }

    private async Task<string?> StatusOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.claims WHERE id = @id", new { id = Guid.Parse(claimId) });
    }
}
