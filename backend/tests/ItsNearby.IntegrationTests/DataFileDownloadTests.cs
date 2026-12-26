using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §3.1; security review S-2): the browser that confirmed the file with a code downloads it for a while.
/// Whoever finds a browser open later, or has another session, needs a code of their own.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DataFileDownloadTests(PostgresFixture database)
{
    [Fact]
    public async Task The_browser_that_confirmed_it_needs_no_other_code_for_15_minutes()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await FileAsync(host, phone, token);
        host.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        var soon = await DownloadAsync(host, token, fileId);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        var later = await DownloadAsync(host, token, fileId);

        Assert.Equal(HttpStatusCode.OK, soon.StatusCode);
        Assert.Equal("{}", await soon.Content.ReadAsStringAsync()); // this file is of the release before 0077
        Assert.Equal((HttpStatusCode.Forbidden, "step_up_required"),
            (later.StatusCode, await AuthTestHost.ErrorCodeOf(later)));
        // Audited once: the refused one gave nothing.
        Assert.Equal(["DATA_EXPORT_REQUESTED PRIVACY USER", "DATA_EXPORT_DOWNLOADED PRIVACY USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, fileId.ToString()));
    }

    [Fact]
    public async Task Another_session_needs_its_own_code_which_then_serves_it_for_a_while()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await FileAsync(host, phone, token);
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));

        var without = await DownloadAsync(host, other, fileId);
        var wrong = await DownloadAsync(host, other, fileId,
            await host.GrantStepUpAsync(phone, other, "ACCOUNT_DELETION"));
        var with = await DownloadAsync(host, other, fileId, await host.GrantStepUpAsync(phone, other, "DATA_EXPORT"));
        var again = await DownloadAsync(host, other, fileId);

        Assert.Equal([HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.OK],
            new[] { without, wrong, with, again }.Select(response => response.StatusCode));
    }

    [Fact]
    public async Task Asking_for_the_file_again_makes_it_this_browsers_to_download()
    {
        // The open request is the first browser's; the second confirmed it with a code too.
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await RequestAsync(host, phone, token);
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));
        var same = await RequestAsync(host, phone, other);
        await FinishAsync(host, fileId);

        var download = await DownloadAsync(host, other, fileId);

        Assert.Equal((fileId, HttpStatusCode.OK), (same, download.StatusCode));
    }

    [Fact]
    public async Task The_stored_file_is_sealed_and_only_the_download_opens_it()
    {
        // S-1: a copy of the database gives nobody's phone away.
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await RequestAsync(host, phone, token);
        await RunWorkerAsync(host, fileId);

        var stored = await StoredAsync(fileId);
        var download = await DownloadAsync(host, token, fileId);

        Assert.Equal((null, (short)1), (stored.Content, stored.KeyVersion));
        Assert.DoesNotContain(phone, Encoding.Latin1.GetString(stored.Ciphertext!));
        Assert.Contains(phone, await download.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_file_moved_to_another_person_s_request_doesn_t_open()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await RequestAsync(host, phone, token);
        await RunWorkerAsync(host, fileId);
        var (otherPhone, otherToken) = await SignInAsync(host);
        var otherId = await RequestAsync(host, otherPhone, otherToken);
        await RunWorkerAsync(host, otherId);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE identity.data_exports SET content_ciphertext = @Ciphertext WHERE request_id = @otherId
                """, new { (await StoredAsync(fileId)).Ciphertext, otherId });

        var download = await DownloadAsync(host, otherToken, otherId);

        Assert.Equal(HttpStatusCode.InternalServerError, download.StatusCode);
        Assert.DoesNotContain(phone, await download.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_new_file_replaces_the_one_before()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var first = await RequestAsync(host, phone, token);
        await RunWorkerAsync(host, first);
        var second = await RequestAsync(host, phone, token);
        await RunWorkerAsync(host, second);
        var older = await DownloadAsync(host, token, first);
        var newer = await DownloadAsync(host, token, second);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (older.StatusCode, newer.StatusCode));
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    });

    private static async Task<(string Phone, string Token)> SignInAsync(AuthTestHost host)
    {
        var phone = AuthTestHost.NewPhone();
        return (phone, AuthTestHost.AccessTokenOf(await host.SignInAsync(phone)));
    }

    private async Task<Guid> FileAsync(AuthTestHost host, string phone, string token)
    {
        var fileId = await RequestAsync(host, phone, token);
        await FinishAsync(host, fileId);
        return fileId;
    }

    private static async Task<Guid> RequestAsync(AuthTestHost host, string phone, string token)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Post, "/v1/me/deletion-requests", token,
            new { kind = DeletionKinds.DataExport }, new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.CreateVersion7().ToString(),
                ["X-Step-Up-Token"] = await host.GrantStepUpAsync(phone, token, "DATA_EXPORT")
            });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    /// <summary>The worker's job for the request, as the worker runs it.</summary>
    private async Task RunWorkerAsync(AuthTestHost host, Guid requestId)
    {
        await using var jobs = new IdentityJobs(host);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await jobs.Processor.HandleAsync(new JobExecution(Guid.CreateVersion7(), DeletionRequestProcessor.JobTypeName,
            JsonSerializer.Serialize(new DeletionRequestJobPayload(requestId), JsonSerializerOptions.Web), 1, null,
            connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<StoredFile> StoredAsync(Guid requestId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<StoredFile>("""
            SELECT content::text AS content, content_ciphertext AS ciphertext, key_version AS keyVersion
            FROM identity.data_exports WHERE request_id = @requestId
            """, new { requestId });
    }

    private sealed record StoredFile(string? Content, byte[]? Ciphertext, short? KeyVersion);

    /// <summary>
    /// The request and its file as the worker of the release before migration 0077 leaves them: in the clear, and still
    /// downloadable for the days it has left.
    /// </summary>
    private async Task FinishAsync(AuthTestHost host, Guid requestId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE identity.deletion_requests SET status = 'COMPLETED', completed_at = now() WHERE id = @requestId;
            INSERT INTO identity.data_exports (request_id, user_id, content, created_at, expires_at)
            SELECT id, user_id, '{}', now(), @expiresAt FROM identity.deletion_requests WHERE id = @requestId;
            """, new { requestId, expiresAt = host.Clock.UtcNow.AddDays(7) });
    }

    private static Task<HttpResponseMessage> DownloadAsync(AuthTestHost host, string token, Guid fileId,
        string? grant = null) =>
        host.SendSignedInAsync(HttpMethod.Get, $"/v1/me/data-exports/{fileId}", token, body: null,
            grant is null ? null : new Dictionary<string, string> { ["X-Step-Up-Token"] = grant });
}
