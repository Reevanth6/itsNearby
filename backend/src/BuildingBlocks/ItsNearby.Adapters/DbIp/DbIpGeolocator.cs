using System.Net;
using ItsNearby.SharedKernel;
using MaxMind.Db;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.DbIp;

/// <summary>
/// LOC-01.7 with DB-IP Lite (DEC-013): looks addresses up in the newest database file in
/// <see cref="DbIpOptions.DatabaseDirectory"/>. The file is memory-mapped, so it costs address space, not heap, and
/// replicas on one host share its pages. At most every <see cref="DbIpOptions.ReloadCheckMinutes"/>, a lookup checks
/// for a newer file and swaps it in. Until the worker's first download there is no file, and every address is
/// unknown. Neither the address nor the answer is logged.
/// </summary>
public sealed class DbIpGeolocator(DbIpOptions options, IClock clock, ILogger<DbIpGeolocator> logger)
    : IIpGeolocator, IDisposable
{
    private static readonly Dictionary<string, object> NoRecord = [];

    // Lock order: _reloadGate, then _readerLock. Lookups hold the read lock only while they read the file; a swap
    // holds the write lock, so the previous reader is disposed only once no lookup can still be using it.
    private readonly Lock _reloadGate = new();
    private readonly ReaderWriterLockSlim _readerLock = new();
    private DateTimeOffset _nextReloadCheck = DateTimeOffset.MinValue;
    private Reader? _reader;
    private string? _loadedFile;

    public Task<IpLocation?> LookupAsync(IPAddress ipAddress, CancellationToken ct)
    {
        ReloadIfDue();
        _readerLock.EnterReadLock();
        try
        {
            return Task.FromResult(LocationOf(_reader?.Find<Dictionary<string, object>>(ipAddress)));
        }
        finally
        {
            _readerLock.ExitReadLock();
        }
    }

    public void Dispose()
    {
        _readerLock.EnterWriteLock();
        try
        {
            _reader?.Dispose();
            _reader = null;
        }
        finally
        {
            _readerLock.ExitWriteLock();
        }
        _readerLock.Dispose();
    }

    private void ReloadIfDue()
    {
        lock (_reloadGate)
        {
            var now = clock.UtcNow;
            if (now < _nextReloadCheck) return;
            _nextReloadCheck = now.AddMinutes(options.ReloadCheckMinutes);
            var newestFile = NewestFile();
            if (newestFile is not null && newestFile != _loadedFile) Load(newestFile);
        }
    }

    private string? NewestFile() =>
        Directory.Exists(options.DatabaseDirectory)
            ? Directory.EnumerateFiles(options.DatabaseDirectory, options.FileSearchPattern).Max(StringComparer.Ordinal)
            : null;

    private void Load(string file)
    {
        Reader nextReader;
        try
        {
            nextReader = new Reader(file, FileAccessMode.MemoryMapped);
        }
        catch (Exception exception) when (exception is IOException or InvalidDatabaseException)
        {
            // The worker validates a file before it gives it its final name, so this is a damaged or vanished file.
            // Keep answering from the current one; the next check tries again.
            logger.LogWarning(exception, "IP database {File} could not be opened", Path.GetFileName(file));
            return;
        }

        Reader? previousReader;
        _readerLock.EnterWriteLock();
        try
        {
            previousReader = _reader;
            _reader = nextReader;
            _loadedFile = file;
        }
        finally
        {
            _readerLock.ExitWriteLock();
        }
        previousReader?.Dispose();
        logger.LogInformation("IP database {File} loaded", Path.GetFileName(file));
    }

    /// <summary>
    /// A DB-IP City Lite record (the GeoIP2 City layout): the country code, the English city name and the point.
    /// </summary>
    private IpLocation? LocationOf(Dictionary<string, object>? record)
    {
        if (Child(record, "country")?.GetValueOrDefault("iso_code") is not string countryCode) return null;
        var location = Child(record, "location") ?? NoRecord;
        GeoPoint? point = location.GetValueOrDefault("latitude") is double lat
            && location.GetValueOrDefault("longitude") is double lon
                ? new GeoPoint(lat, lon)
                : null;
        var city = Child(Child(record, "city"), "names")?.GetValueOrDefault("en") as string;
        return new IpLocation(countryCode, city, point, options.CityAccuracyKm, DbIpOptions.Attribution);
    }

    private static Dictionary<string, object>? Child(Dictionary<string, object>? record, string key) =>
        record?.GetValueOrDefault(key) as Dictionary<string, object>;
}
