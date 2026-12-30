using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-050: claim evidence files taken through upload, complete and the scan, as the worker would.</summary>
internal static class EvidenceFiles
{
    public static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 a shop licence");
    public static readonly byte[] Png = ItsNearby.UnitTests.ImageBytes.Png();

    /// <summary>
    /// A file of the caller's own; scanned clean unless <paramref name="isScanned"/> is false. The content is a
    /// filler PDF or PNG unless given, and the upload names <paramref name="businessId"/> when given (ST-052 slice 4).
    /// </summary>
    public static async Task<string> UploadAsync(ProviderApiTestHost host, PostgresFixture database,
        string accessToken, string mimeType, bool isScanned = true, byte[]? content = null, string? businessId = null)
    {
        content ??= mimeType == "application/pdf" ? Pdf : Png;
        var created = await host.PostAsync("/v1/media/uploads", accessToken, new
        {
            purpose = "CLAIM_EVIDENCE", businessId, mimeType, sizeBytes = content.Length, rightsAttestation = true
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var mediaId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("mediaId").GetString()!;
        var storage = host.Auth.Services.GetRequiredService<FakeObjectStorage>();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var objectKey = await connection.ExecuteScalarAsync<string>(
            "SELECT original_object_key FROM media.media_assets WHERE id = @id", new { id = Guid.Parse(mediaId) });
        storage.Put(objectKey!, content, mimeType);
        var complete = await host.SendAsync(HttpMethod.Post, $"/v1/media/{mediaId}/complete", accessToken,
            new { sha256 = Convert.ToHexString(SHA256.HashData(content)), requestAi = false });
        Assert.Equal(HttpStatusCode.Accepted, complete.StatusCode);
        if (!isScanned) return mediaId;

        await using var transaction = await connection.BeginTransactionAsync();
        var scan = new MediaScanJob(storage, new FakeMalwareScanner(), new StorefrontPoints(), new MediaOptions(),
            new SystemClock(), NullLogger<MediaScanJob>.Instance);
        await scan.HandleAsync(new JobExecution(Guid.CreateVersion7(), scan.JobType,
            JsonSerializer.Serialize(new { mediaId }), 1, null, connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
        return mediaId;
    }

    public static async Task DeleteAllAsync(PostgresFixture database)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            DELETE FROM platform.job_attempts
              WHERE job_id IN (SELECT id FROM platform.jobs WHERE type LIKE 'media.%');
            DELETE FROM platform.dead_letters
              WHERE source_id IN (SELECT id FROM platform.jobs WHERE type LIKE 'media.%');
            DELETE FROM platform.jobs WHERE type LIKE 'media.%';
            DELETE FROM media.media_assets;
            """);
    }
}
