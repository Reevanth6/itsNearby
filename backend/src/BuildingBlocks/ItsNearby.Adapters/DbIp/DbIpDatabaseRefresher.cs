using System.IO.Compression;
using System.Net;
using ItsNearby.SharedKernel;
using MaxMind.Db;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.DbIp;

/// <summary>
/// 03 §1.7 "offline IP database file refreshed monthly by a worker job" (DEC-013). Downloads the current month's DB-IP
/// Lite file once DB-IP publishes it, checks that it opens as a city database, and only then gives it its final name,
/// so <see cref="DbIpGeolocator"/> never sees a partial file. Keeps the newest <see cref="DbIpOptions.KeptFileCount"/>
/// files. Safe to run again: a month already downloaded is not fetched twice.
/// </summary>
public sealed class DbIpDatabaseRefresher(HttpClient http, DbIpOptions options, IClock clock,
    ILogger<DbIpDatabaseRefresher> logger)
{
    private const string DownloadSuffix = ".download";
    private const string CityDatabaseTypePrefix = "DBIP-City";

    /// <summary>True when a new month's file was downloaded.</summary>
    public async Task<bool> RefreshAsync(CancellationToken ct)
    {
        var month = clock.UtcNow;
        var file = Path.Combine(options.DatabaseDirectory, options.FileNameFor(month));
        var isDownloaded = !File.Exists(file) && await DownloadAsync(options.DownloadUrlFor(month), file, ct);
        DeleteOldFiles();
        return isDownloaded;
    }

    private async Task<bool> DownloadAsync(string url, string file, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // DB-IP publishes early in the month; until then the previous month's file stays in use.
            logger.LogInformation("IP database {File} is not published yet", Path.GetFileName(file));
            return false;
        }
        response.EnsureSuccessStatusCode();

        Directory.CreateDirectory(options.DatabaseDirectory);
        var partialFile = file + DownloadSuffix;
        try
        {
            await using (var compressed = await response.Content.ReadAsStreamAsync(ct))
            await using (var database = new GZipStream(compressed, CompressionMode.Decompress))
            await using (var partial = File.Create(partialFile))
                await database.CopyToAsync(partial, ct);
            EnsureCityDatabase(partialFile);
            File.Move(partialFile, file);
        }
        finally
        {
            File.Delete(partialFile);
        }
        logger.LogInformation("IP database {File} downloaded", Path.GetFileName(file));
        return true;
    }

    /// <summary>A truncated or wrong file fails here, before the API can load it.</summary>
    private static void EnsureCityDatabase(string file)
    {
        using var reader = new Reader(file, FileAccessMode.MemoryMapped);
        if (!reader.Metadata.DatabaseType.StartsWith(CityDatabaseTypePrefix, StringComparison.Ordinal))
            throw new InvalidDatabaseException($"Expected a {CityDatabaseTypePrefix} database, got " +
                $"{reader.Metadata.DatabaseType}.");
    }

    private void DeleteOldFiles()
    {
        if (!Directory.Exists(options.DatabaseDirectory)) return;
        var oldFiles = Directory.EnumerateFiles(options.DatabaseDirectory, options.FileSearchPattern)
            .OrderDescending(StringComparer.Ordinal).Skip(options.KeptFileCount);
        foreach (var oldFile in oldFiles)
            File.Delete(oldFile);
    }
}
