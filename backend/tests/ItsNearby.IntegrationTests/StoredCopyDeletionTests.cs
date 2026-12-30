using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.ImageBytes;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-078 (DEC-036, LOC-05): a deleted file leaves nothing in storage, neither the upload nor the copy its scan
/// made: also when the scan failed for good, was still running, or the upload URL was still valid. The jobs run as
/// the worker runs them, through the JobRunner, on a clock the test moves.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StoredCopyDeletionTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Jpg = "image/jpeg";

    /// <summary>After the URL's 10 minutes and the sweep's margin of an hour, counted from the deletion.</summary>
    private static readonly TimeSpan SweepAge = TimeSpan.FromMinutes(70);

    private static readonly byte[] PhotoWithLocation = Jpeg(ExifSegment(GpsTiff(12.90031, 77.6)));

    private readonly TestClock _clock = new();

    public Task InitializeAsync() => EvidenceFiles.DeleteAllAsync(database);

    public Task DisposeAsync() => EvidenceFiles.DeleteAllAsync(database);

    [Fact]
    public async Task A_photo_whose_scan_failed_for_good_leaves_nothing_after_30_days()
    {
        await using var host = new ProviderApiTestHost(database);
        var storage = StorageOf(host);
        var photo = await UploadAsync(host);
        var brokenScanner = new ScriptedScanner(() => Task.FromResult(ScanVerdict.Error));
        while (await ScanJobStatusAsync() != "DEAD")
        {
            _clock.Advance(TimeSpan.FromDays(1)); // past any backoff
            await RunDueJobsAsync(storage, brokenScanner);
        }
        // What the bug left behind: the copy is made before the scan, so it still has the photo's location.
        Assert.NotNull(ExifGps.Read(Jpg, await BytesOfAsync(storage, photo.ScannedKey)));

        _clock.Advance(TimeSpan.FromDays(31));
        await RunJobAsync(new UnheldEvidenceCleanup(Scheduler(), _clock, new MediaOptions()));
        await RunDueJobsAsync(storage, brokenScanner);

        Assert.True(await IsDeletedAsync(photo.Id));
        Assert.False(storage.Contains(photo.UploadKey));
        Assert.False(storage.Contains(photo.ScannedKey));
    }

    [Fact]
    public async Task A_copy_a_scan_stores_after_the_files_deletion_is_swept()
    {
        await using var host = new ProviderApiTestHost(database);
        var storage = StorageOf(host);
        var photo = await UploadAsync(host);
        // The account closes while the scanner reads: both objects are deleted, then the scan stores its result.
        var slowScanner = new ScriptedScanner(async () =>
        {
            await DeleteFilesOfOwnerAsync(photo.Id);
            await RunJobAsync(new MediaObjectDeletionJob(storage), new MediaObjectDeletionPayload(photo.Id));
            Assert.False(storage.Contains(photo.ScannedKey));
            return ScanVerdict.Clean;
        });
        _clock.Advance(TimeSpan.FromMinutes(1));
        await RunDueJobsAsync(storage, slowScanner);
        Assert.True(storage.Contains(photo.ScannedKey));

        _clock.Advance(SweepAge);
        await RunJobAsync(new UnfinishedUploadCleanup(storage, _clock, new MediaOptions()));

        Assert.False(storage.Contains(photo.ScannedKey));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_upload_that_arrives_after_the_files_deletion_is_swept_once_its_url_expired(bool isCompleted)
    {
        await using var host = new ProviderApiTestHost(database);
        var storage = StorageOf(host);
        var photo = await UploadAsync(host, isCompleted);
        await ExecuteAsync("UPDATE media.media_assets SET created_at = now() - interval '2 hours' WHERE id = @id",
            new { photo.Id }); // so that only the time since the deletion counts
        await DeleteFilesOfOwnerAsync(photo.Id);
        await RunJobAsync(new MediaObjectDeletionJob(storage), new MediaObjectDeletionPayload(photo.Id));
        storage.Put(photo.UploadKey, PhotoWithLocation, Jpg); // while the URL is still valid

        _clock.Advance(SweepAge - TimeSpan.FromMinutes(1));
        await RunJobAsync(new UnfinishedUploadCleanup(storage, _clock, new MediaOptions()));
        Assert.True(storage.Contains(photo.UploadKey)); // too early: another PUT or a running scan could follow

        _clock.Advance(TimeSpan.FromMinutes(2));
        await RunJobAsync(new UnfinishedUploadCleanup(storage, _clock, new MediaOptions()));
        Assert.False(storage.Contains(photo.UploadKey));
        Assert.True(await IsSweptAsync(photo.Id));
    }

    /// <summary>Storage was down for hours; the file's upload key had been swept while the file was kept.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_scanned_file_whose_deletion_job_gave_up_is_swept(bool isDeletedByClaimRetention)
    {
        await using var host = new ProviderApiTestHost(database);
        var storage = StorageOf(host);
        var cleanup = new UnfinishedUploadCleanup(storage, _clock, new MediaOptions());
        var photo = await UploadAsync(host);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await RunDueJobsAsync(storage, new ScriptedScanner(() => Task.FromResult(ScanVerdict.Clean)));
        _clock.Advance(SweepAge);
        await RunJobAsync(cleanup);
        Assert.True(await IsSweptAsync(photo.Id));
        Assert.True(storage.Contains(photo.ScannedKey)); // a kept file keeps its copy

        if (isDeletedByClaimRetention) await DeleteFileOfPurgedClaimAsync(photo.Id);
        else await DeleteFilesOfOwnerAsync(photo.Id);
        await RunJobAsync(cleanup);

        Assert.True(await IsDeletedAsync(photo.Id));
        Assert.False(storage.Contains(photo.ScannedKey));
    }

    [Fact]
    public async Task An_upload_purged_as_never_completed_takes_no_second_place_in_the_sweep()
    {
        await using var host = new ProviderApiTestHost(database);
        var storage = StorageOf(host);
        var photo = await UploadAsync(host, isCompleted: false);
        var cleanup = new UnfinishedUploadCleanup(storage, _clock, new MediaOptions());
        _clock.Advance(TimeSpan.FromHours(25));
        await RunJobAsync(cleanup);
        Assert.True(await IsDeletedAsync(photo.Id));
        Assert.False(storage.Contains(photo.UploadKey));

        _clock.Advance(TimeSpan.FromHours(2));
        await RunJobAsync(cleanup);

        Assert.False(await IsSweptAsync(photo.Id)); // its URL had expired before the purge
    }

    /// <summary>A photo put to its upload URL; completed, so that its scan is queued, unless said otherwise.</summary>
    private async Task<StoredFile> UploadAsync(ProviderApiTestHost host, bool isCompleted = true)
    {
        var uploader = await host.SignInAsync();
        if (isCompleted)
        {
            var id = Guid.Parse(await EvidenceFiles.UploadAsync(host, database, uploader, Jpg, isScanned: false,
                content: PhotoWithLocation));
            return new StoredFile(id, await ObjectKeyOfAsync(id));
        }
        var created = await host.PostAsync("/v1/media/uploads", uploader, new
        {
            purpose = "CLAIM_EVIDENCE", mimeType = Jpg, sizeBytes = PhotoWithLocation.Length, rightsAttestation = true
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var pendingId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("mediaId").GetGuid();
        var pending = new StoredFile(pendingId, await ObjectKeyOfAsync(pendingId));
        StorageOf(host).Put(pending.UploadKey, PhotoWithLocation, Jpg);
        return pending;
    }

    /// <summary>What Media does when the owner's account closes (EVT-04), without its queued job.</summary>
    private Task DeleteFilesOfOwnerAsync(Guid mediaId) =>
        DeleteWithoutJobAsync(mediaId, (connection, transaction, owner) =>
            new UnheldEvidence(new ClaimEvidenceHolds(), Scheduler()).DeleteAsync(connection, transaction, owner,
                DateTimeOffset.MaxValue, correlationId: null, CancellationToken.None));

    /// <summary>What Media does with evidence past its claim's retention (OD-11), without its queued job.</summary>
    private Task DeleteFileOfPurgedClaimAsync(Guid mediaId) =>
        DeleteWithoutJobAsync(mediaId, (connection, transaction, owner) =>
        {
            var purged = new IntegrationEvent(Guid.CreateVersion7(), ProviderEvents.ClaimEvidencePurged, 1, "Claim",
                Guid.CreateVersion7(), _clock.UtcNow, Guid.CreateVersion7(), null, null, JsonSerializer.Serialize(
                    new ClaimEvidencePurgedPayload(owner, [mediaId]), JsonSerializerOptions.Web));
            return new EvidenceDeletion(Scheduler()).HandleAsync(new EventDelivery(purged, connection, transaction),
                CancellationToken.None);
        });

    private async Task DeleteWithoutJobAsync(Guid mediaId,
        Func<NpgsqlConnection, NpgsqlTransaction, Guid, Task> deleteFilesAsync)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var owner = await connection.ExecuteScalarAsync<Guid>(
            "SELECT owner_user_id FROM media.media_assets WHERE id = @mediaId", new { mediaId });
        await using var transaction = await connection.BeginTransactionAsync();
        await deleteFilesAsync(connection, transaction, owner);
        await transaction.CommitAsync();
        await connection.ExecuteAsync("DELETE FROM platform.jobs WHERE type = @type",
            new { type = MediaObjectDeletionJob.JobTypeName });
    }

    private JobScheduler Scheduler() => new(new UuidV7Generator(), _clock);

    /// <summary>Every due media job, through the JobRunner, until none is due.</summary>
    private async Task RunDueJobsAsync(IObjectStorage storage, IMalwareScanner scanner)
    {
        IJobHandler[] handlers =
        [
            new MediaScanJob(storage, scanner, new StorefrontPoints(), new MediaOptions(), _clock,
                NullLogger<MediaScanJob>.Instance),
            new UnheldEvidenceOwnerJob(new UnheldEvidence(new ClaimEvidenceHolds(), Scheduler())),
            new MediaObjectDeletionJob(storage)
        ];
        var runner = new JobRunner(Jobs.DefaultQueue, database.DataSource, handlers, _clock, new UuidV7Generator(),
            new JobMetrics(TestMeters.Factory, []), NullLogger<JobRunner>.Instance);
        var byType = handlers.ToDictionary(handler => handler.JobType);
        while (await runner.RunNextAsync(byType, CancellationToken.None)) { }
    }

    /// <summary>One handler on its own, in one transaction that then commits.</summary>
    private async Task RunJobAsync(IJobHandler handler, object? payload = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await handler.HandleAsync(new JobExecution(Guid.CreateVersion7(), handler.JobType,
            JsonSerializer.Serialize(payload ?? new { }, JsonSerializerOptions.Web), 1, null, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    private static FakeObjectStorage StorageOf(ProviderApiTestHost host) =>
        host.Auth.Services.GetRequiredService<FakeObjectStorage>();

    private static async Task<byte[]> BytesOfAsync(FakeObjectStorage storage, string key)
    {
        await using var stored = await storage.OpenReadAsync(key, CancellationToken.None);
        using var copy = new MemoryStream();
        await stored.CopyToAsync(copy);
        return copy.ToArray();
    }

    private Task<string?> ScanJobStatusAsync() => ScalarAsync<string>(
        "SELECT status FROM platform.jobs WHERE type = @type", new { type = MediaScanJob.JobTypeName });

    private async Task<string> ObjectKeyOfAsync(Guid id) => (await ScalarAsync<string>(
        "SELECT original_object_key FROM media.media_assets WHERE id = @id", new { id }))!;

    private Task<bool> IsDeletedAsync(Guid id) => ScalarAsync<bool>(
        "SELECT deleted_at IS NOT NULL FROM media.media_assets WHERE id = @id", new { id });

    private Task<bool> IsSweptAsync(Guid id) => ScalarAsync<bool>(
        "SELECT upload_key_swept_at IS NOT NULL FROM media.media_assets WHERE id = @id", new { id });

    private async Task<T?> ScalarAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private sealed record StoredFile(Guid Id, string UploadKey)
    {
        public string ScannedKey => "scanned/" + UploadKey;
    }

    /// <summary>A scanner that does what the test says before it answers.</summary>
    private sealed class ScriptedScanner(Func<Task<ScanVerdict>> scan) : IMalwareScanner
    {
        public Task<ScanVerdict> ScanAsync(Stream content, CancellationToken ct) => scan();
    }
}
