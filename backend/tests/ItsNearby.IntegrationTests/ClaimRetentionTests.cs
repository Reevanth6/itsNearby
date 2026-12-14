using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 3b: claim evidence kept for its retention and then purged (OD-11, PROV-02.3), its files deleted by
/// Media, and a deleted account's claims and drafts (EVT-04; security review ST-050 S-7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimRetentionTests(PostgresFixture database) : IAsyncLifetime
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
    public async Task Evidence_is_purged_when_its_claims_retention_ends()
    {
        await using var host = new ProviderApiTestHost(database);
        var rejected = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var approved = await ClosedClaimAsync(host, "APPROVED", TimeSpan.FromDays(400));
        var withdrawn = await ClosedClaimAsync(host, "WITHDRAWN", TimeSpan.FromDays(10));

        await RunRetentionAsync();

        Assert.NotNull(await PurgedAtAsync(rejected.EvidenceId));
        Assert.Null(await PurgedAtAsync(approved.EvidenceId)); // 3 years after an approval
        Assert.Null(await PurgedAtAsync(withdrawn.EvidenceId));
        var approvedUntil = await RetentionUntilAsync(approved.EvidenceId);
        Assert.InRange(approvedUntil!.Value, DateTime.UtcNow.AddDays(694), DateTime.UtcNow.AddDays(696));
        var purgedFiles = await PurgedFilesAsync(rejected.ClaimantId);
        Assert.Equal(2, purgedFiles.Count); // the GST certificate and the storefront photo
        Assert.Contains(rejected.MediaId, purgedFiles);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Null(await connection.ExecuteScalarAsync<byte[]?>(
            "SELECT reference_ciphertext FROM provider.claim_evidence WHERE id = @id",
            new { id = rejected.EvidenceId }));
        Assert.Contains("EVIDENCE_PURGED PRIVACY SYSTEM", await AuditAboutAsync(rejected.EvidenceId));
        Assert.DoesNotContain("EVIDENCE_PURGED PRIVACY SYSTEM", await AuditAboutAsync(approved.EvidenceId));
    }

    [Fact]
    public async Task An_appeal_keeps_the_evidence_and_undates_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(10));
        await RunRetentionAsync();
        Assert.NotNull(await RetentionUntilAsync(claim.EvidenceId));
        await MoveAsync(claim.ClaimId, "APPEALED", TimeSpan.Zero);

        await RunRetentionAsync();

        Assert.Null(await RetentionUntilAsync(claim.EvidenceId));
    }

    [Fact]
    public async Task A_file_another_claim_still_holds_is_not_deleted()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var second = await host.ClaimAsync(claim.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        var secondClaim = (await ProviderApiTestHost.JsonAsync(second)).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await AttachRawAsync(host, claim.AccessToken, secondClaim,
            claim.MediaId)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await AttachRawAsync(host, claim.AccessToken, secondClaim,
            claim.PhotoId, "STOREFRONT_PHOTO")).StatusCode);

        await RunRetentionAsync();

        Assert.NotNull(await PurgedAtAsync(claim.EvidenceId));
        Assert.Empty(await PurgedFilesAsync(claim.ClaimantId)); // both files still held: no event
    }

    [Fact]
    public async Task A_purged_file_cannot_be_attached_again()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        await RunRetentionAsync();
        var second = await host.ClaimAsync(claim.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        var secondClaim = (await ProviderApiTestHost.JsonAsync(second)).GetProperty("id").GetString()!;

        var attach = await AttachRawAsync(host, claim.AccessToken, secondClaim, claim.MediaId);

        Assert.Equal("evidence_not_ready", await AuthTestHost.ErrorCodeOf(attach));
    }

    [Fact]
    public async Task An_attach_and_a_purge_at_once_never_leave_a_held_file_deleted()
    {
        await using var host = new ProviderApiTestHost(database);
        var claim = await ClosedClaimAsync(host, "REJECTED", TimeSpan.FromDays(366));
        var second = await host.ClaimAsync(claim.AccessToken, ClosedBusiness, "RECLAIM_UNMANAGED");
        var secondClaim = (await ProviderApiTestHost.JsonAsync(second)).GetProperty("id").GetString()!;
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT pg_advisory_xact_lock(@lockKind, hashtext(@claimant::text))",
            new { lockKind = ProviderLocks.ClaimantClaims, claimant = claim.ClaimantId }, held);

        // CS-48: both wait on the claimant lock, so they really overlap; then one goes first.
        var attach = AttachRawAsync(host, claim.AccessToken, secondClaim, claim.MediaId);
        var purge = RunRetentionAsync();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, gate.ProcessID, waiting: 2));
        await held.RollbackAsync();
        var attached = (await attach).StatusCode == HttpStatusCode.Created;
        await purge;

        Assert.NotNull(await PurgedAtAsync(claim.EvidenceId));
        Assert.Equal(!attached, (await PurgedFilesAsync(claim.ClaimantId)).Contains(claim.MediaId));
    }

    [Fact]
    public async Task Media_deletes_the_claimants_purged_evidence_files_only()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var mine = Guid.Parse(await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf"));
        var someoneElses = Guid.Parse(await EvidenceFiles.UploadAsync(host, database, await host.SignInAsync(),
            "application/pdf"));
        var claimantId = await OwnerOfAsync(mine);
        var storage = host.Auth.Services.GetRequiredService<FakeObjectStorage>();
        var purged = PurgedEvent(new ClaimEvidencePurgedPayload(claimantId, [mine, someoneElses]));

        await DeliverAsync(new EvidenceDeletion(new JobScheduler(new UuidV7Generator(), new SystemClock())), purged);
        await DeliverAsync(new EvidenceDeletion(new JobScheduler(new UuidV7Generator(), new SystemClock())), purged);
        var key = await ObjectKeyOfAsync(mine);
        await RunAsync(new MediaObjectDeletionJob(storage), new MediaObjectDeletionPayload(mine));
        await RunAsync(new MediaObjectDeletionJob(storage), new MediaObjectDeletionPayload(someoneElses));

        Assert.False(storage.Contains(key));
        Assert.True(storage.Contains(await ObjectKeyOfAsync(someoneElses)));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM platform.jobs WHERE type = @type",
            new { type = MediaObjectDeletionJob.JobTypeName }));
        Assert.Null(await connection.ExecuteScalarAsync<DateTime?>(
            "SELECT deleted_at FROM media.media_assets WHERE id = @someoneElses", new { someoneElses }));
    }

    [Fact]
    public async Task A_purge_event_without_files_is_refused()
    {
        var deletion = new EvidenceDeletion(new JobScheduler(new UuidV7Generator(), new SystemClock()));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(deletion, PurgedEvent(new { claimantUserId = Guid.NewGuid() })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => DeliverAsync(deletion, PurgedEvent(null!)));
    }

    [Fact]
    public async Task A_deleted_account_withdraws_its_open_claims_and_archives_its_drafts()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var draft = await host.CreateDraftAsync(claimant);
        var onDraft = await ClaimOfAsync(host, claimant, draft, "NEW_BUSINESS_VERIFICATION");
        var submitted = await ClaimOfAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        await ReadyAndSubmitAsync(host, claimant, submitted);
        var claimantId = await ClaimantOfAsync(submitted);

        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), DeletionRequested(claimantId));
        await DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), DeletionRequested(claimantId));

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.All(await connection.QueryAsync<(string, string?)>("""
            SELECT claim.status, history.reason_code FROM provider.claims claim
            JOIN provider.claim_status_history history
              ON history.claim_id = claim.id AND history.to_status = 'WITHDRAWN'
            WHERE claim.id = ANY(@ids)
            """, new { ids = new[] { Guid.Parse(onDraft), Guid.Parse(submitted) } }),
            row => Assert.Equal(("WITHDRAWN", "ACCOUNT_DELETED"), row));
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM provider.claim_status_history WHERE reason_code = 'ACCOUNT_DELETED'"
            + " AND claim_id = ANY(@ids)", new { ids = new[] { Guid.Parse(onDraft), Guid.Parse(submitted) } }));
        Assert.Equal("CLOSED", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.verification_cases WHERE claim_id = @id",
            new { id = Guid.Parse(submitted) }));
        Assert.Equal("ARCHIVED", await connection.ExecuteScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @id", new { id = Guid.Parse(draft) }));
        Assert.Equal("PUBLISHED", await connection.ExecuteScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @id",
            new { id = Guid.Parse(ClosedBusiness) }));
        // ST-090: once each, though the event came twice; the worker acted for the user.
        Assert.Single(await AuditAboutAsync(Guid.Parse(onDraft)), "CLAIM_WITHDRAWN OWNERSHIP SERVICE");
        Assert.Equal(["BUSINESS_ARCHIVED OWNERSHIP SERVICE"], await AuditAboutAsync(Guid.Parse(draft)));
    }

    [Fact]
    public async Task A_deletion_event_without_a_user_is_refused()
    {
        var empty = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountDeletionRequested, 1, "User",
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, null, "null");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(new ClaimantDeletion(new UuidV7Generator(), TestAudit.Log), empty));
    }

    [Fact]
    public async Task A_withdrawn_submitted_claim_closes_its_case()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        await ReadyAndSubmitAsync(host, claimant, claimId);

        var withdraw = await host.PostAsync($"/v1/provider/claims/{claimId}/withdraw", claimant);

        Assert.Equal(HttpStatusCode.OK, withdraw.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("CLOSED", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.verification_cases WHERE claim_id = @id",
            new { id = Guid.Parse(claimId) }));
        Assert.Equal("CLAIM_WITHDRAWN OWNERSHIP USER", (await AuditAboutAsync(Guid.Parse(claimId)))[^1]);
    }

    [Fact]
    public void The_worker_runs_retention_daily_and_refuses_a_retention_inside_the_appeal_window()
    {
        var services = new ServiceCollection().AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton(TestAudit.Log);
        ProviderModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        static IConfiguration Settings(params (string Key, string Value)[] settings) => new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting =>
                new KeyValuePair<string, string?>($"Provider:Claims:{setting.Key}", setting.Value))).Build();

        var provider = services.BuildServiceProvider();
        var media = new ServiceCollection().AddSingleton<JobScheduler>().AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton<IClock, SystemClock>().AddSingleton<IObjectStorage>(new FakeObjectStorage())
            .AddSingleton<IClaimEvidenceHolds, ClaimEvidenceHolds>();
        MediaModule.RegisterJobs(media, new ConfigurationBuilder().Build());

        Assert.Contains(provider.GetServices<RecurringJob>(), job => job == ClaimEvidenceRetentionJob.Schedule);
        Assert.Contains(provider.GetServices<IEventConsumer>(),
            consumer => (consumer.ConsumerName, consumer.Queue) == (ClaimantDeletion.Name, Jobs.DefaultQueue));
        Assert.Contains(media.BuildServiceProvider().GetServices<IEventConsumer>(),
            consumer => (consumer.ConsumerName, consumer.Queue) == (EvidenceDeletion.Name, Jobs.DefaultQueue));
        Assert.Throws<InvalidOperationException>(() =>
            ClaimReviewOptions.From(Settings(("RejectedRetentionDays", "30"))));
        Assert.All(["ApprovedRetentionDays", "ClosedRetentionDays"], setting =>
            Assert.Throws<InvalidOperationException>(() => ClaimReviewOptions.From(Settings((setting, "0")))));
    }

    private sealed record ClosedClaim(string AccessToken, Guid ClaimantId, string ClaimId, Guid EvidenceId,
        Guid MediaId, Guid PhotoId);

    /// <summary>A submitted claim on "Closed Plumbing" with a GSTIN, moved to an end state some time ago.</summary>
    private async Task<ClosedClaim> ClosedClaimAsync(ProviderApiTestHost host, string status, TimeSpan ago)
    {
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOfAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf");
        var attach = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType = "GST_CERTIFICATE", mediaAssetId = mediaId, reference = "29ABCDE1234F1Z5" });
        var evidenceId = Guid.Parse((await ProviderApiTestHost.JsonAsync(attach)).GetProperty("id").GetString()!);
        var photoId = Guid.Parse(await EvidenceFiles.UploadAsync(host, database, claimant, "image/png"));
        Assert.Equal(HttpStatusCode.Created,
            (await AttachRawAsync(host, claimant, claimId, photoId, "STOREFRONT_PHOTO")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant)).StatusCode);
        await MoveAsync(claimId, status, ago);
        return new ClosedClaim(claimant, await ClaimantOfAsync(claimId), claimId, evidenceId, Guid.Parse(mediaId),
            photoId);
    }

    private async Task ReadyAndSubmitAsync(ProviderApiTestHost host, string claimant, string claimId)
    {
        Assert.Equal(HttpStatusCode.Created, (await AttachRawAsync(host, claimant, claimId,
            Guid.Parse(await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf")),
            "TRADE_LICENSE")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await AttachRawAsync(host, claimant, claimId,
            Guid.Parse(await EvidenceFiles.UploadAsync(host, database, claimant, "image/png")),
            "STOREFRONT_PHOTO")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant)).StatusCode);
    }

    /// <summary>Stands in for the moderator (ST-052): the claim's status and its history row, some time ago.</summary>
    private async Task MoveAsync(string claimId, string status, TimeSpan ago)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.claims SET status = @status, decided_at = now() - @ago WHERE id = @id;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, occurred_at)
            VALUES (@historyId, @id, 'IN_REVIEW', @status, now() - @ago);
            """, new { id = Guid.Parse(claimId), status, ago, historyId = Guid.CreateVersion7() });
    }

    private static Task<HttpResponseMessage> AttachRawAsync(ProviderApiTestHost host, string claimant,
        string claimId, Guid mediaId, string evidenceType = "UTILITY_BILL") =>
        host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = mediaId, reference = (string?)null });

    private static async Task<string> ClaimOfAsync(ProviderApiTestHost host, string claimant, string businessId,
        string claimType)
    {
        var created = await host.ClaimAsync(claimant, businessId, claimType);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString()!;
    }

    private async Task RunRetentionAsync()
    {
        var job = new ClaimEvidenceRetentionJob(new OutboxWriter(new UuidV7Generator()), new ClaimReviewOptions(),
            TestAudit.Log);
        await RunAsync(job, new { });
    }

    private async Task RunAsync(IJobHandler job, object payload)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType,
            JsonSerializer.Serialize(payload, Jobs.PayloadJson), 1, null, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task DeliverAsync(IEventConsumer consumer, IntegrationEvent delivered)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(delivered, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private static IntegrationEvent PurgedEvent(object payload) => new(Guid.CreateVersion7(),
        ProviderEvents.ClaimEvidencePurged, 1, "Claim", Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.CreateVersion7(),
        null, null, JsonSerializer.Serialize(payload, OutboxJson));

    private static IntegrationEvent DeletionRequested(Guid userId) => new(Guid.CreateVersion7(),
        IdentityEvents.AccountDeletionRequested, 1, "User", userId, DateTimeOffset.UtcNow, Guid.CreateVersion7(),
        null, userId, JsonSerializer.Serialize(new AccountDeletionRequestedPayload(userId, Guid.CreateVersion7()),
            OutboxJson));

    /// <summary>The files the claimant's ClaimEvidencePurged events name.</summary>
    private async Task<List<Guid>> PurgedFilesAsync(Guid claimantId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var payloads = await connection.QueryAsync<string>(
            "SELECT payload::text FROM platform.outbox_events WHERE type = @type AND aggregate_id = @claimantId",
            new { type = ProviderEvents.ClaimEvidencePurged, claimantId });
        return payloads.SelectMany(payload =>
            JsonSerializer.Deserialize<ClaimEvidencePurgedPayload>(payload, OutboxJson)!.MediaAssetIds).ToList();
    }

    private Task<List<string>> AuditAboutAsync(Guid targetId) =>
        TestAudit.RowsAboutAsync(database.DataSource, targetId.ToString());

    private Task<DateTime?> PurgedAtAsync(Guid evidenceId) =>
        ScalarAsync<DateTime?>("SELECT purged_at FROM provider.claim_evidence WHERE id = @id", evidenceId);

    private Task<DateTime?> RetentionUntilAsync(Guid evidenceId) =>
        ScalarAsync<DateTime?>("SELECT retention_until FROM provider.claim_evidence WHERE id = @id", evidenceId);

    private async Task<Guid> ClaimantOfAsync(string claimId) =>
        await ScalarAsync<Guid>("SELECT claimant_user_id FROM provider.claims WHERE id = @id", Guid.Parse(claimId));

    private Task<Guid> OwnerOfAsync(Guid mediaId) =>
        ScalarAsync<Guid>("SELECT owner_user_id FROM media.media_assets WHERE id = @id", mediaId);

    private async Task<string> ObjectKeyOfAsync(Guid mediaId) =>
        (await ScalarAsync<string>("SELECT original_object_key FROM media.media_assets WHERE id = @id", mediaId))!;

    private async Task<T?> ScalarAsync<T>(string sql, Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<T>(sql, new { id });
    }
}
