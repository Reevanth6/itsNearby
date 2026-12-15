using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 2: signed uploads of claim evidence and their scan (API-60.1–60.3, IMG-03.1, SM-07, NFR-08;
/// security review ST-050 S-5). The API's fake storage stands in for the uploader's PUT.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MediaApiTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 a shop licence");

    public Task InitializeAsync() => DeleteMediaAsync();

    public Task DisposeAsync() => DeleteMediaAsync();

    [Fact]
    public async Task An_uploaded_clean_file_is_scanned_and_ready()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();

        var created = await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length);
        var mediaId = created.GetProperty("mediaId").GetString()!;
        Assert.Equal("PUT", created.GetProperty("upload").GetProperty("method").GetString());
        await PutAsync(host, mediaId, Pdf, "application/pdf");
        var completed = await CompleteAsync(host, uploader, mediaId, Sha256Of(Pdf));
        Assert.Equal(HttpStatusCode.Accepted, completed.StatusCode);
        Assert.Equal("UPLOADED", (await ProviderApiTestHost.JsonAsync(completed))
            .GetProperty("processingStatus").GetString());
        await ScanAsync(host, mediaId);

        var media = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/media/{mediaId}", uploader));
        Assert.Equal("READY", media.GetProperty("processingStatus").GetString());
        Assert.Equal("NOT_REQUIRED", media.GetProperty("moderationStatus").GetString());
        Assert.Equal(JsonValueKind.Null, media.GetProperty("blockReason").ValueKind);
    }

    [Fact]
    public async Task A_repeated_complete_queues_one_scan()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var mediaId = await UploadAsync(host, uploader, Pdf, "application/pdf");

        var again = await CompleteAsync(host, uploader, mediaId, Sha256Of(Pdf));

        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM platform.jobs WHERE type = 'media.scan'"));
    }

    [Theory]
    [InlineData("infected")]
    [InlineData("wrong-type")]
    [InlineData("wrong-hash")]
    public async Task A_bad_file_is_blocked_and_deleted(string fault)
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var content = fault switch
        {
            "infected" => Encoding.ASCII.GetBytes("%PDF-1.7 " + FakeMalwareScanner.EicarTestString),
            "wrong-type" => Encoding.ASCII.GetBytes("MZ an executable"),
            _ => Pdf
        };
        var created = await CreateUploadAsync(host, uploader, "application/pdf", content.Length);
        var mediaId = created.GetProperty("mediaId").GetString()!;
        await PutAsync(host, mediaId, content, "application/pdf");
        var sha256 = fault == "wrong-hash" ? Sha256Of([1, 2, 3]) : Sha256Of(content);
        Assert.Equal(HttpStatusCode.Accepted, (await CompleteAsync(host, uploader, mediaId, sha256)).StatusCode);

        await ScanAsync(host, mediaId);

        var media = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/media/{mediaId}", uploader));
        Assert.Equal("BLOCKED", media.GetProperty("processingStatus").GetString());
        Assert.Equal(fault == "infected" ? "malware_detected" : "decode_failed",
            media.GetProperty("blockReason").GetString());
        Assert.False(Storage(host).Contains(await ObjectKeyOfAsync(mediaId)));
    }

    [Fact]
    public async Task An_upload_without_the_rights_attestation_is_refused()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();

        var response = await host.PostAsync("/v1/media/uploads", uploader,
            new { purpose = "CLAIM_EVIDENCE", mimeType = "image/png", sizeBytes = 8, rightsAttestation = false });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_file_replaced_after_complete_is_scanned_as_copied_and_kept_apart()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var mediaId = await UploadAsync(host, uploader, Pdf, "application/pdf");
        var uploadKey = await ObjectKeyOfAsync(mediaId);

        await ScanAsync(host, mediaId);
        // The upload URL is still valid: a later PUT must not change what was scanned (architect review 2a).
        Storage(host).Put(uploadKey, Encoding.ASCII.GetBytes(FakeMalwareScanner.EicarTestString), "application/pdf");

        var scannedKey = await ObjectKeyOfAsync(mediaId);
        Assert.Equal("READY", await StatusOfAsync(mediaId));
        Assert.Equal("scanned/" + uploadKey, scannedKey);
        await using var scanned = await Storage(host).OpenReadAsync(scannedKey, CancellationToken.None);
        using var copy = new MemoryStream();
        await scanned.CopyToAsync(copy);
        Assert.Equal(Pdf, copy.ToArray());
    }

    [Theory]
    [InlineData("larger")]
    [InlineData("missing")]
    public async Task A_file_replaced_or_removed_before_the_scan_is_blocked(string change)
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var mediaId = await UploadAsync(host, uploader, Pdf, "application/pdf");
        var uploadKey = await ObjectKeyOfAsync(mediaId);
        if (change == "larger") Storage(host).Put(uploadKey, [.. Pdf, .. new byte[1024]], "application/pdf");
        else await Storage(host).DeleteAsync(uploadKey, CancellationToken.None);

        await ScanAsync(host, mediaId);

        Assert.Equal("BLOCKED", await StatusOfAsync(mediaId));
        Assert.False(Storage(host).Contains(uploadKey));
        Assert.False(Storage(host).Contains("scanned/" + uploadKey));
    }

    [Fact]
    public async Task A_scanner_error_leaves_the_file_for_a_retry()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var mediaId = await UploadAsync(host, uploader, Pdf, "application/pdf");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ScanAsync(host, mediaId, new StubScanner(ScanVerdict.Error)));

        Assert.Equal("UPLOADED", await StatusOfAsync(mediaId));
        Assert.True(Storage(host).Contains(await ObjectKeyOfAsync(mediaId)));
    }

    [Fact]
    public async Task A_scan_of_a_file_no_longer_uploaded_does_nothing()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var created = await CreateUploadAsync(host, uploader, "image/png", 8);

        await ScanAsync(host, created.GetProperty("mediaId").GetString()!);

        Assert.Equal("PENDING_UPLOAD", await StatusOfAsync(created.GetProperty("mediaId").GetString()!));
    }

    [Theory]
    [InlineData("OFFER_IMAGE", "application/pdf", 100, HttpStatusCode.BadRequest)]
    [InlineData("CLAIM_EVIDENCE", "application/pdf", -1, HttpStatusCode.BadRequest)]
    [InlineData("CLAIM_EVIDENCE", "image/gif", 100, HttpStatusCode.UnsupportedMediaType)]
    [InlineData("CLAIM_EVIDENCE", null, 100, HttpStatusCode.UnsupportedMediaType)]
    [InlineData("CLAIM_EVIDENCE", "image/jpeg", 0, HttpStatusCode.BadRequest)]
    [InlineData("CLAIM_EVIDENCE", "image/jpeg", 10 * 1024 * 1024 + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task An_upload_outside_the_rules_is_refused(string purpose, string? mimeType, long sizeBytes,
        HttpStatusCode expected)
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();

        var response = await host.PostAsync("/v1/media/uploads", uploader,
            new { purpose, mimeType, sizeBytes, rightsAttestation = true });

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("zz00000000000000000000000000000000000000000000000000000000000000")]
    public async Task A_complete_without_a_valid_hash_is_refused(string? sha256)
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var created = await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length);

        var response = await CompleteAsync(host, uploader, created.GetProperty("mediaId").GetString()!, sha256);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_complete_before_the_upload_or_at_another_size_is_refused()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var mediaId = (await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length + 1))
            .GetProperty("mediaId").GetString()!;

        var early = await CompleteAsync(host, uploader, mediaId, Sha256Of(Pdf));
        await PutAsync(host, mediaId, Pdf, "application/pdf");
        var resized = await CompleteAsync(host, uploader, mediaId, Sha256Of(Pdf));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, early.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, resized.StatusCode);
        Assert.Equal("PENDING_UPLOAD", await StatusOfAsync(mediaId));
    }

    [Fact]
    public async Task Another_users_file_is_not_found()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var mediaId = (await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length))
            .GetProperty("mediaId").GetString()!;
        await PutAsync(host, mediaId, Pdf, "application/pdf");

        var read = await host.SendAsync(HttpMethod.Get, $"/v1/media/{mediaId}", stranger);
        var complete = await CompleteAsync(host, stranger, mediaId, Sha256Of(Pdf));

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode); // API-04.2
        Assert.Equal(HttpStatusCode.NotFound, complete.StatusCode);
        Assert.Equal("PENDING_UPLOAD", await StatusOfAsync(mediaId));
    }

    [Fact]
    public async Task A_user_uploads_at_most_twenty_files_a_day()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        for (var upload = 0; upload < 20; upload++) await CreateUploadAsync(host, uploader, "image/png", 8);

        var response = await host.PostAsync("/v1/media/uploads", uploader,
            new { purpose = "CLAIM_EVIDENCE", mimeType = "image/png", sizeBytes = 8, rightsAttestation = true });

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode); // security review ST-050 S-5
    }

    [Fact]
    public async Task An_upload_never_completed_is_purged_after_a_day()
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var staleId = (await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length))
            .GetProperty("mediaId").GetString()!;
        await PutAsync(host, staleId, Pdf, "application/pdf");
        var freshId = (await CreateUploadAsync(host, uploader, "application/pdf", Pdf.Length))
            .GetProperty("mediaId").GetString()!;
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE media.media_assets SET created_at = now() - interval '25 hours' WHERE id = @id",
                new { id = Guid.Parse(staleId) });

        await RunAsync(new UnfinishedUploadCleanup(Storage(host), new SystemClock(), new MediaOptions()), "{}");

        Assert.Equal("FAILED", await StatusOfAsync(staleId));
        Assert.False(Storage(host).Contains(await ObjectKeyOfAsync(staleId)));
        Assert.Equal("PENDING_UPLOAD", await StatusOfAsync(freshId));
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.SendAsync(HttpMethod.Get, $"/v1/media/{staleId}", uploader)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_put_after_the_scan_is_deleted_once_the_url_expired(bool isBlocked)
    {
        await using var host = new ProviderApiTestHost(database);
        var uploader = await host.SignInAsync();
        var content = isBlocked ? Encoding.ASCII.GetBytes("MZ not a pdf") : Pdf;
        var mediaId = await UploadAsync(host, uploader, content, "application/pdf");
        var uploadKey = await ObjectKeyOfAsync(mediaId);
        await ScanAsync(host, mediaId);
        Storage(host).Put(uploadKey, content, "application/pdf"); // the URL was still valid (architect review 2a)
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE media.media_assets SET created_at = now() - interval '71 minutes' WHERE id = @id",
                new { id = Guid.Parse(mediaId) });

        await RunAsync(new UnfinishedUploadCleanup(Storage(host), new SystemClock(), new MediaOptions()), "{}");
        await RunAsync(new UnfinishedUploadCleanup(Storage(host), new SystemClock(), new MediaOptions()), "{}");

        Assert.False(Storage(host).Contains(uploadKey));
        Assert.Equal(isBlocked ? "BLOCKED" : "READY", await StatusOfAsync(mediaId));
        Assert.Equal(!isBlocked, Storage(host).Contains("scanned/" + uploadKey));
        await using var check = await database.DataSource.OpenConnectionAsync();
        Assert.True(await check.ExecuteScalarAsync<bool>(
            "SELECT upload_key_swept_at IS NOT NULL FROM media.media_assets WHERE id = @id",
            new { id = Guid.Parse(mediaId) }));
    }

    private static async Task<JsonElement> CreateUploadAsync(ProviderApiTestHost host, string accessToken,
        string mimeType, long sizeBytes)
    {
        var response = await host.PostAsync("/v1/media/uploads", accessToken,
            new { purpose = "CLAIM_EVIDENCE", mimeType, sizeBytes, rightsAttestation = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>Creates, uploads and completes a file; returns its id.</summary>
    private async Task<string> UploadAsync(ProviderApiTestHost host, string accessToken, byte[] content,
        string mimeType)
    {
        var mediaId = (await CreateUploadAsync(host, accessToken, mimeType, content.Length))
            .GetProperty("mediaId").GetString()!;
        await PutAsync(host, mediaId, content, mimeType);
        Assert.Equal(HttpStatusCode.Accepted,
            (await CompleteAsync(host, accessToken, mediaId, Sha256Of(content))).StatusCode);
        return mediaId;
    }

    private static Task<HttpResponseMessage> CompleteAsync(ProviderApiTestHost host, string accessToken,
        string mediaId, string? sha256) =>
        host.SendAsync(HttpMethod.Post, $"/v1/media/{mediaId}/complete", accessToken,
            new { sha256, requestAi = false });

    private async Task PutAsync(ProviderApiTestHost host, string mediaId, byte[] content, string mimeType) =>
        Storage(host).Put(await ObjectKeyOfAsync(mediaId), content, mimeType);

    private static FakeObjectStorage Storage(ProviderApiTestHost host) =>
        host.Auth.Services.GetRequiredService<FakeObjectStorage>();

    private Task ScanAsync(ProviderApiTestHost host, string mediaId, IMalwareScanner? scanner = null) =>
        RunAsync(new MediaScanJob(Storage(host), scanner ?? new FakeMalwareScanner(), new StorefrontPoints(),
            new MediaOptions(), new SystemClock(), NullLogger<MediaScanJob>.Instance),
            JsonSerializer.Serialize(new { mediaId }));

    /// <summary>Runs a handler the way the job runner does: in one transaction that then commits.</summary>
    private async Task RunAsync(IJobHandler handler, string payload)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await handler.HandleAsync(new JobExecution(Guid.CreateVersion7(), handler.JobType, payload, 1, null,
            connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<string> StatusOfAsync(string mediaId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT processing_status FROM media.media_assets WHERE id = @id", new { id = Guid.Parse(mediaId) }) ?? "";
    }

    private async Task<string> ObjectKeyOfAsync(string mediaId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT original_object_key FROM media.media_assets WHERE id = @id", new { id = Guid.Parse(mediaId) })
            ?? "";
    }

    private static string Sha256Of(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    private async Task DeleteMediaAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            DELETE FROM platform.jobs WHERE type LIKE 'media.%';
            DELETE FROM media.media_assets;
            """);
    }

    private sealed class StubScanner(ScanVerdict verdict) : IMalwareScanner
    {
        public Task<ScanVerdict> ScanAsync(Stream content, CancellationToken ct) => Task.FromResult(verdict);
    }
}
