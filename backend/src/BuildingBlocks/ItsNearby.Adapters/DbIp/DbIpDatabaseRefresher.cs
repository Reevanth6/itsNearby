using System.Buffers;
using System.IO.Compression;
using System.Net;
using ItsNearby.Adapters.Resilience;
using ItsNearby.SharedKernel;
using MaxMind.Db;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.DbIp;

/// <summary>
/// 03 §1.7 "offline IP database file refreshed monthly by a worker job" (DEC-013). Downloads the current month's DB-IP
/// Lite file once DB-IP publishes it, checks that it opens as a city database, and only then gives it its final name,
/// so <see cref="DbIpGeolocator"/> never sees a partial file. Keeps the newest <see cref="DbIpOptions.KeptFileCount"/>
/// files. Safe to run again, and twice at once: a month already downloaded is not fetched again, each attempt writes
/// its own partial file, and the month's file is always one whole, checked file.
/// </summary>
public sealed class DbIpDatabaseRefresher(IHttpClientFactory httpClientFactory, DbIpOptions options, IClock clock,
    ILogger<DbIpDatabaseRefresher> logger)
{
    /// <summary>The named client, created per run so the factory can rotate its handler (ARC-06).</summary>
    public const string HttpClientName = "DbIp";

    /// <summary>The <c>external_calls_total</c> adapter label (ARC-06.1): one per download, check included.</summary>
    public const string AdapterName = "ipdb.dbip";

    private const string CityDatabaseTypePrefix = "DBIP-City";
    private const long BytesPerMegabyte = 1024 * 1024;
    private const int CopyBufferBytes = 81920;

    /// <summary>Every attempt ends within the download timeout: a partial file this old was left by a crash.</summary>
    private static readonly TimeSpan AbandonedPartialFileAge = TimeSpan.FromDays(1);

    /// <summary>True when this run put a new month's file in place.</summary>
    public async Task<bool> RefreshAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var file = Path.Combine(options.DatabaseDirectory, options.FileNameFor(now));
        var isDownloaded = !File.Exists(file)
            && await DownloadWithinTimeoutAsync(options.DownloadUrlFor(now), file, ct);
        DeleteOldFiles(now);
        return isDownloaded;
    }

    /// <summary>
    /// One deadline for headers, body and check: <see cref="HttpClient.Timeout"/> stops at the headers when the body
    /// is streamed, and a stalled body would otherwise hold the worker's job slot past the job's lease (ARC-04.6).
    /// </summary>
    private async Task<bool> DownloadWithinTimeoutAsync(string url, string file, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.DownloadTimeoutSeconds));
        try
        {
            return await ExternalCallMetrics.MeasureAsync(AdapterName, () => DownloadAsync(url, file, deadline.Token),
                ct);
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"The IP database download took longer than {options.DownloadTimeoutSeconds} s.", exception);
        }
    }

    private async Task<bool> DownloadAsync(string url, string file, CancellationToken ct)
    {
        using var http = httpClientFactory.CreateClient(HttpClientName);
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // DB-IP publishes early in the month; until then the previous month's file stays in use.
            logger.LogInformation("IP database {File} is not published yet", Path.GetFileName(file));
            return false;
        }
        response.EnsureSuccessStatusCode();

        Directory.CreateDirectory(options.DatabaseDirectory);
        // Its own name per attempt: an attempt on another worker (a lease taken over) must never write into, or
        // delete, this one's file.
        var partialFile = $"{file}.{Guid.NewGuid():N}{DbIpOptions.PartialFileSuffix}";
        try
        {
            await using (var compressed = await response.Content.ReadAsStreamAsync(ct))
            await using (var database = new GZipStream(compressed, CompressionMode.Decompress))
            await using (var partial = new FileStream(partialFile, FileMode.CreateNew, FileAccess.Write))
                await CopyWithinLimitAsync(database, partial, ct);
            EnsureCityDatabase(partialFile);
            return MoveIntoPlace(partialFile, file);
        }
        finally
        {
            File.Delete(partialFile);
        }
    }

    /// <summary>Unpacks no more than the limit: a small download can unpack to any size.</summary>
    private async Task CopyWithinLimitAsync(Stream database, Stream file, CancellationToken ct)
    {
        var maxBytes = options.MaxDatabaseMegabytes * BytesPerMegabyte;
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferBytes);
        try
        {
            long written = 0;
            int read;
            while ((read = await database.ReadAsync(buffer, ct)) > 0)
            {
                written += read;
                if (written > maxBytes)
                    throw new InvalidDataException(
                        $"The IP database is larger than {options.MaxDatabaseMegabytes} MB unpacked.");
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>A truncated or wrong file fails here, before the API can load it.</summary>
    private static void EnsureCityDatabase(string file)
    {
        using var reader = new Reader(file, FileAccessMode.MemoryMapped);
        if (!reader.Metadata.DatabaseType.StartsWith(CityDatabaseTypePrefix, StringComparison.Ordinal))
            throw new InvalidDatabaseException($"Expected a {CityDatabaseTypePrefix} database, got " +
                $"{reader.Metadata.DatabaseType}.");
    }

    /// <summary>
    /// Asks not to overwrite. Windows refuses atomically, so a second attempt to finish is dropped; on Linux .NET may
    /// check, then call rename(2), and both may succeed. rename(2) replaces atomically because the partial file is in
    /// the same directory (never move it elsewhere: across file systems a move is a copy). Both files passed the
    /// check, so either way the month's file is one whole, checked file.
    /// </summary>
    private bool MoveIntoPlace(string partialFile, string file)
    {
        try
        {
            File.Move(partialFile, file);
        }
        catch (IOException) when (File.Exists(file))
        {
            logger.LogInformation("IP database {File} was put in place by another attempt", Path.GetFileName(file));
            return false;
        }
        logger.LogInformation("IP database {File} downloaded", Path.GetFileName(file));
        return true;
    }

    private void DeleteOldFiles(DateTimeOffset now)
    {
        if (!Directory.Exists(options.DatabaseDirectory)) return;
        var oldFiles = Directory.EnumerateFiles(options.DatabaseDirectory, options.FileSearchPattern)
            .OrderDescending(StringComparer.Ordinal).Skip(options.KeptFileCount);
        var abandonedCutoff = (now - AbandonedPartialFileAge).UtcDateTime;
        var abandonedPartialFiles = Directory.EnumerateFiles(options.DatabaseDirectory,
                options.PartialFileSearchPattern)
            .Where(partialFile => File.GetLastWriteTimeUtc(partialFile) < abandonedCutoff);
        foreach (var oldFile in oldFiles.Concat(abandonedPartialFiles).ToList())
            File.Delete(oldFile);
    }
}
