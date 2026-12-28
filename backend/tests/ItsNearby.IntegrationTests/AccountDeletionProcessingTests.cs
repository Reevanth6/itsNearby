using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-015 (DEC-008): deletion and export requests are carried out right away by the worker's jobs (ID-05.1,
/// ID-05.3, DB-01.4, AC-ID-05.a). The jobs run in-process here, built the way the worker builds them.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountDeletionProcessingTests(PostgresFixture database)
{
    private const string Version = "draft-2026-11"; // appsettings.json Identity:Privacy

    // Several step-up codes per test: lift the per-phone send limits and the guest bucket for these tests only.
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    };

    [Fact]
    public async Task A_deletion_anonymises_the_account_right_away_and_keeps_only_the_retention_records()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var otherDevice = await host.SignInAsync(phone);
        var signedIn = await host.SignInAsync(phone);
        var userId = UserIdOf(signedIn);
        await RecordRequiredConsentsAsync(host, signedIn);
        await GrantModeratorAsync(userId);
        var requestId = await RequestAsync(host, phone, signedIn, DeletionKinds.AccountDeletion);

        await RunJobsAsync(host);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var request = await connection.QuerySingleAsync<(string Status, DateTime? CompletedAt)>(
            "SELECT status, completed_at FROM identity.deletion_requests WHERE id = @requestId", new { requestId });
        Assert.Equal("COMPLETED", request.Status);
        Assert.NotNull(request.CompletedAt);
        Assert.Equal(1, await ServiceAuditCountAsync("ACCOUNT_DELETED", requestId));
        var user = await connection.QuerySingleAsync<(string Phone, string? Name, string Status, DateTime? ClosedAt)>(
            "SELECT phone_e164, display_name, status, closed_at FROM identity.users WHERE id = @userId",
            new { userId });
        Assert.Matches("^anon:[0-9a-f]{64}$", user.Phone);
        Assert.Null(user.Name);
        Assert.Equal("ANONYMISED", user.Status);
        Assert.NotNull(user.ClosedAt);
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM identity.sessions WHERE user_id = @id", userId));
        // EVT-04: AccountClosed commits with the anonymisation, once no session is left (security review S-10).
        Assert.Equal(1, await CountAsync(
            "SELECT count(*) FROM platform.outbox_events WHERE type = 'AccountClosed' AND aggregate_id = @id", userId));
        // Security records for 24 h (05 §4), counted by the SMS limits; the hourly purge removes them (ARC-04.8).
        Assert.True(await CountAsync(
            "SELECT count(*) FROM identity.otp_challenges WHERE phone_e164 = @id", phone) > 0);
        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM platform.idempotency_keys WHERE scope = @id", userId.ToString()));
        Assert.Equal(3, await CountAsync("SELECT count(*) FROM identity.consents WHERE user_id = @id", userId));
        // No staff or business list shows a deleted account as active (DB-01.4, CS-47).
        var role = await connection.QuerySingleAsync<(string Status, DateTime? RevokedAt, string? Reason)>(
            "SELECT status, revoked_at, revoke_reason FROM identity.role_assignments WHERE user_id = @userId",
            new { userId });
        Assert.Equal(("REVOKED", "ACCOUNT_DELETED"), (role.Status, role.Reason));
        Assert.NotNull(role.RevokedAt);
        // Every device is signed out for good.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(otherDevice))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.SendSignedInAsync(HttpMethod.Get, "/v1/me",
            AuthTestHost.AccessTokenOf(signedIn))).StatusCode);
        // The phone is free again: signing in creates a new account.
        var again = await host.SignInAsync(phone);
        Assert.True(again.GetProperty("isNewUser").GetBoolean());
        Assert.NotEqual(userId, UserIdOf(again));
    }

    [Fact]
    public async Task Codes_sent_before_the_deletion_still_count_toward_the_phone_send_limit()
    {
        // T-01 SMS pumping: deleting the account and signing up again must not reset the limits (DB-01.1).
        await using var host = new AuthTestHost(database); // default limits: 5 sends per phone per hour
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone); // sign-in code 1
        // The code that confirms the deletion is asked from the session, so it is counted in that lane (DEC-096).
        await RequestAsync(host, phone, signedIn, DeletionKinds.AccountDeletion);
        await RunJobsAsync(host);

        var allowed = new List<HttpStatusCode>();
        for (var send = 2; send <= 5; send++) allowed.Add((await host.RequestChallengeAsync(phone)).StatusCode);
        var sixth = await host.RequestChallengeAsync(phone);

        // The sign-in code sent before the deletion is still the hour's first: four more, not five.
        Assert.All(allowed, status => Assert.Equal(HttpStatusCode.Accepted, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
    }

    [Theory]
    [InlineData(DeletionKinds.DataExport)]
    [InlineData(DeletionKinds.AccountDeletion)]
    public async Task A_request_whose_job_failed_for_good_is_carried_out_when_it_is_asked_for_again(string kind)
    {
        // BUG-036: the request stays REQUESTED behind its DEAD job, and is the one a repeat finds.
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var requestId = await RequestAsync(host, phone, signedIn, kind);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            Assert.Equal(1, await connection.ExecuteAsync("""
                UPDATE platform.jobs SET status = 'DEAD' WHERE payload ->> 'requestId' = @id AND status = 'QUEUED'
                """, new { id = requestId.ToString() }));

        var again = await RequestAsync(host, phone, signedIn, kind);
        var andAgain = await RequestAsync(host, phone, signedIn, kind);
        var queued = await CountAsync("""
            SELECT count(*) FROM platform.jobs WHERE payload ->> 'requestId' = @id::text AND status = 'QUEUED'
            """, requestId);
        await RunJobsAsync(host);

        Assert.Equal((requestId, requestId), (again, andAgain));
        Assert.Equal(1, queued);
        Assert.Equal("COMPLETED", await StatusOfAsync(requestId));
    }

    [Fact]
    public async Task A_deletion_and_an_export_of_the_same_user_take_turns_on_two_workers()
    {
        // The export finishes first and holds the user's lock; the deletion waits, then removes the export file.
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var exportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);
        var deletionId = await RequestAsync(host, phone, signedIn, DeletionKinds.AccountDeletion);
        await using var handlers = new IdentityJobs(host);

        await using (var exportWorker = await WorkerTransactionAsync())
        {
            await handlers.Processor.HandleAsync(exportWorker.Run(exportId), CancellationToken.None);
            var deletion = RunInOwnTransactionAsync(handlers.Processor, deletionId);
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            Assert.False(deletion.IsCompleted); // waiting for the user's lock
            await exportWorker.CommitAsync();
            await deletion;
        }

        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM identity.data_exports WHERE request_id = @id", exportId));
        Assert.Equal("COMPLETED", await StatusOfAsync(exportId));
        Assert.Equal("COMPLETED", await StatusOfAsync(deletionId));
    }

    [Fact]
    public async Task An_export_waiting_behind_a_deletion_finds_its_request_cancelled()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var exportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);
        var deletionId = await RequestAsync(host, phone, signedIn, DeletionKinds.AccountDeletion);
        await using var handlers = new IdentityJobs(host);

        await using (var deletionWorker = await WorkerTransactionAsync())
        {
            await handlers.Processor.HandleAsync(deletionWorker.Run(deletionId), CancellationToken.None);
            var export = RunInOwnTransactionAsync(handlers.Processor, exportId);
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            Assert.False(export.IsCompleted); // waiting for the user's lock
            await deletionWorker.CommitAsync();
            await export;
        }

        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM identity.data_exports WHERE request_id = @id", exportId));
        Assert.Equal("CANCELLED", await StatusOfAsync(exportId));
        Assert.Equal("COMPLETED", await StatusOfAsync(deletionId));
    }

    [Fact]
    public async Task A_deletion_removes_finished_exports_and_cancels_the_open_ones()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var finishedExportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);
        await RunJobsAsync(host);
        var deletionId = await RequestAsync(host, phone, signedIn, DeletionKinds.AccountDeletion);
        // Asked for after the deletion, so its job runs after the deletion's job.
        var openExportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);

        await RunJobsAsync(host);

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM identity.data_exports WHERE request_id = @id", finishedExportId));
        var openExport = await connection.QuerySingleAsync<(string Status, string? Reason)>(
            "SELECT status, blocked_reason FROM identity.deletion_requests WHERE id = @openExportId",
            new { openExportId });
        Assert.Equal(("CANCELLED", "ACCOUNT_DELETED"), openExport);
        Assert.Equal("COMPLETED", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM identity.deletion_requests WHERE id = @deletionId", new { deletionId }));
    }

    [Fact]
    public async Task An_export_is_downloadable_by_its_owner_for_7_days_then_deleted()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        await host.SendSignedInAsync(HttpMethod.Patch, "/v1/me", AuthTestHost.AccessTokenOf(signedIn),
            new { displayName = "Asha" });
        await RecordRequiredConsentsAsync(host, signedIn);
        var exportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);

        var beforeRun = await DownloadAsync(host, signedIn, exportId);
        await RunJobsAsync(host);
        var ready = await DownloadAsync(host, signedIn, exportId);
        Assert.Equal(1, await ServiceAuditCountAsync("DATA_EXPORT_CREATED", exportId));

        Assert.Equal(HttpStatusCode.Conflict, beforeRun.StatusCode);
        Assert.Equal("conflict", await AuthTestHost.ErrorCodeOf(beforeRun));
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.True(ready.Headers.CacheControl?.NoStore); // personal data: never cached
        Assert.Equal("application/json", ready.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["nosniff"], ready.Headers.GetValues("X-Content-Type-Options")); // not escaped for HTML
        Assert.Equal("peeknear-your-data.json", ready.Content.Headers.ContentDisposition?.FileName);
        var export = JsonDocument.Parse(await ready.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(DataFileBuilder.CurrentFormat, export.GetProperty("format").GetInt32());
        var account = export.GetProperty("account");
        var profile = account.GetProperty("profile");
        Assert.Equal(phone, profile.GetProperty("phone").GetString()); // the user's own data: the full number
        Assert.Equal("Asha", profile.GetProperty("displayName").GetString());
        Assert.Equal(3, account.GetProperty("consents").GetArrayLength());
        var device = Assert.Single(account.GetProperty("devices").EnumerateArray());
        Assert.Equal("ANDROID", device.GetProperty("clientType").GetString());
        Assert.Equal("device-1", device.GetProperty("deviceId").GetString());
        Assert.Equal("DATA_EXPORT", account.GetProperty("requests")[0].GetProperty("kind").GetString());

        host.Clock.Advance(TimeSpan.FromDays(7));
        var expired = await DownloadAsync(host, signedIn, exportId);
        await RunJobsAsync(host);

        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.Equal(0, await CountAsync(
            "SELECT count(*) FROM identity.data_exports WHERE request_id = @id", exportId));
    }

    [Fact]
    public async Task Only_the_owner_can_download_and_only_exports_are_downloadable()
    {
        // API-04.2: another user's export, a deletion request and an unknown id all look the same.
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var owner = await host.SignInAsync(phone);
        var someoneElse = await host.SignInAsync(AuthTestHost.NewPhone());
        var exportId = await RequestAsync(host, phone, owner, DeletionKinds.DataExport);
        await RunJobsAsync(host);
        var deletionId = await RequestAsync(host, phone, owner, DeletionKinds.AccountDeletion); // not run yet

        var otherUsers = await DownloadAsync(host, someoneElse, exportId);
        var unknown = await DownloadAsync(host, owner, Guid.CreateVersion7());
        var deletionRequest = await DownloadAsync(host, owner, deletionId);

        Assert.All([otherUsers, unknown, deletionRequest],
            response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal("not_found", await AuthTestHost.ErrorCodeOf(otherUsers));
    }

    [Fact]
    public async Task A_logged_out_access_token_cannot_download()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var exportId = await RequestAsync(host, phone, signedIn, DeletionKinds.DataExport);
        await RunJobsAsync(host);
        await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await DownloadAsync(host, signedIn, exportId)).StatusCode);
    }

    /// <summary>Grants the user an ACTIVE MODERATOR role, as the ops SQL step does until ST-102.</summary>
    private async Task GrantModeratorAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'MODERATOR')",
            new { id = Guid.CreateVersion7(), userId });
    }

    /// <summary>
    /// Runs every due job the way the worker does: Identity's handlers from IdentityModule.RegisterJobs, run by
    /// the JobRunner until none is due.
    /// </summary>
    private async Task RunJobsAsync(AuthTestHost host)
    {
        await using var handlers = new IdentityJobs(host);
        var runner = new JobRunner(Jobs.DefaultQueue, database.DataSource, handlers.ByType.Values, host.Clock,
            new UuidV7Generator(), new JobMetrics(TestMeters.Factory, []), NullLogger<JobRunner>.Instance);
        while (await runner.RunNextAsync(handlers.ByType, CancellationToken.None)) { }
    }

    /// <summary>One worker's job transaction, held open so a test can line up a second worker behind it.</summary>
    private sealed class WorkerTransaction(Npgsql.NpgsqlConnection connection, Npgsql.NpgsqlTransaction transaction)
        : IAsyncDisposable
    {
        public JobExecution Run(Guid requestId) => new(Guid.CreateVersion7(), DeletionRequestProcessor.JobTypeName,
            JsonSerializer.Serialize(new DeletionRequestJobPayload(requestId), JsonSerializerOptions.Web), 1, null,
            connection, transaction);

        public Task CommitAsync() => transaction.CommitAsync();

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private async Task<WorkerTransaction> WorkerTransactionAsync()
    {
        var connection = await database.DataSource.OpenConnectionAsync();
        return new WorkerTransaction(connection, await connection.BeginTransactionAsync());
    }

    private async Task RunInOwnTransactionAsync(IJobHandler processor, Guid requestId)
    {
        await using var worker = await WorkerTransactionAsync();
        await processor.HandleAsync(worker.Run(requestId), CancellationToken.None);
        await worker.CommitAsync();
    }

    private async Task<string?> StatusOfAsync(Guid requestId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string?>(
            "SELECT status FROM identity.deletion_requests WHERE id = @requestId", new { requestId });
    }

    private static async Task<Guid> RequestAsync(AuthTestHost host, string phone, JsonElement signedIn, string kind)
    {
        var accessToken = AuthTestHost.AccessTokenOf(signedIn);
        var purpose = DeletionKinds.StepUpPurposeByKind[kind];
        var grant = await host.GrantStepUpAsync(phone, accessToken, purpose);
        var response = await host.SendSignedInAsync(HttpMethod.Post, "/v1/me/deletion-requests", accessToken,
            new { kind }, new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.CreateVersion7().ToString(), ["X-Step-Up-Token"] = grant
            });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task RecordRequiredConsentsAsync(AuthTestHost host, JsonElement signedIn)
    {
        var consents = ConsentTypes.Required.Select(type => new { type, granted = true, policyVersion = Version });
        var response = await host.SendSignedInAsync(HttpMethod.Put, "/v1/me/consents",
            AuthTestHost.AccessTokenOf(signedIn), new { consents });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static Task<HttpResponseMessage> DownloadAsync(AuthTestHost host, JsonElement signedIn, Guid exportId) =>
        host.SendSignedInAsync(HttpMethod.Get, $"/v1/me/data-exports/{exportId}", AuthTestHost.AccessTokenOf(signedIn));

    /// <summary>ST-090: the worker's rows name the user it acted for, as a SERVICE actor.</summary>
    private async Task<int> ServiceAuditCountAsync(string action, Guid requestId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            """
            SELECT count(*)::int FROM admin.audit_events
            WHERE target_id = @requestId AND action = @action AND actor_type = 'SERVICE' AND actor_id IS NOT NULL
            """, new { requestId, action });
    }

    private async Task<int> CountAsync(string sql, object id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(sql, new { id });
    }

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();
}
