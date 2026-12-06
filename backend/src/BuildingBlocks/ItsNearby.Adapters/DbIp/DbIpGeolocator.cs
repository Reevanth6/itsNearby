using System.Net;
using ItsNearby.SharedKernel;
using MaxMind.Db;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Adapters.DbIp;

/// <summary>
/// LOC-01.7 with DB-IP Lite (DEC-013): looks addresses up in the newest database file in
/// <see cref="DbIpOptions.DatabaseDirectory"/>. The file is memory-mapped, so it costs address space, not heap, and
/// replicas on one host share its pages. About every <see cref="DbIpOptions.ReloadCheckMinutes"/>, one lookup checks
/// for a newer file and swaps it in while the others keep answering from the current one, so API instances may answer
/// from different months' files for up to that long. (A lookup that raced a check may repeat it; it usually finds the
/// same file, and at worst loads a newer one a little early.) Until the worker's first download there is no file, and
/// every address is unknown (also for lookups that arrive while the first file is opened). Neither the address nor
/// the answer is logged.
/// </summary>
public sealed class DbIpGeolocator(DbIpOptions options, IClock clock, ILogger<DbIpGeolocator> logger)
    : IIpGeolocator, IDisposable
{
    // Lock order: _reloadGate, then _readerLock. Lookups hold the read lock only while they read the file; a swap
    // holds the write lock, so the previous reader is disposed only once no lookup can still be using it. A lookup
    // never waits for the gate: it only tries it, so the file I/O of a check never holds lookups up.
    private readonly Lock _reloadGate = new();
    private readonly ReaderWriterLockSlim _readerLock = new();
    private long _nextReloadCheckTicks;
    private Reader? _reader;
    private string? _loadedFile;
    private bool _isDisposed;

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

    /// <summary>Waits for a check in progress, so a reader it opens is disposed too. Safe to call twice.</summary>
    public void Dispose()
    {
        lock (_reloadGate)
        {
            if (_isDisposed) return;
            _isDisposed = true;
            Swap(null, null);
            _readerLock.Dispose();
        }
    }

    private void ReloadIfDue()
    {
        var now = clock.UtcNow;
        if (now.UtcTicks < Interlocked.Read(ref _nextReloadCheckTicks) || !_reloadGate.TryEnter()) return;
        try
        {
            if (_isDisposed) return;
            Interlocked.Exchange(ref _nextReloadCheckTicks, now.AddMinutes(options.ReloadCheckMinutes).UtcTicks);
            if (OpenNewerFile() is not { } newer) return;
            Swap(newer.Reader, newer.File);
            logger.LogInformation("IP database {File} loaded", Path.GetFileName(newer.File));
        }
        finally
        {
            _reloadGate.Exit();
        }
    }

    /// <summary>The newest file, opened, when it is not the one in use; else null.</summary>
    private (Reader Reader, string File)? OpenNewerFile()
    {
        try
        {
            var newestFile = Directory.Exists(options.DatabaseDirectory)
                ? Directory.EnumerateFiles(options.DatabaseDirectory, options.FileSearchPattern)
                    .Max(StringComparer.Ordinal)
                : null;
            return newestFile is null || newestFile == _loadedFile
                ? null
                : (new Reader(newestFile, FileAccessMode.MemoryMapped), newestFile);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or InvalidDatabaseException)
        {
            // The worker checks a file before it gives it its final name, so this is a damaged, empty, vanished or
            // unreadable file or directory (an empty file can't be memory-mapped: ArgumentException). Keep answering
            // from the current file; the next check tries again. LOC-01.7 falls back to LOC-01.3 meanwhile.
            logger.LogWarning(exception, "IP database in {Directory} could not be opened", options.DatabaseDirectory);
            return null;
        }
    }

    private void Swap(Reader? nextReader, string? file)
    {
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
    }

    /// <summary>
    /// A DB-IP City Lite record (the GeoIP2 City layout): the country code, the English city name and the point.
    /// </summary>
    private IpLocation? LocationOf(Dictionary<string, object>? record)
    {
        if (Child(record, "country")?.GetValueOrDefault("iso_code") is not string countryCode) return null;
        var location = Child(record, "location");
        GeoPoint? point = location?.GetValueOrDefault("latitude") is double lat
            && location.GetValueOrDefault("longitude") is double lon
                ? new GeoPoint(lat, lon)
                : null;
        var city = Child(Child(record, "city"), "names")?.GetValueOrDefault("en") as string;
        return new IpLocation(countryCode, city, point, options.CityAccuracyKm, DbIpOptions.Attribution);
    }

    private static Dictionary<string, object>? Child(Dictionary<string, object>? record, string key) =>
        record?.GetValueOrDefault(key) as Dictionary<string, object>;
}
