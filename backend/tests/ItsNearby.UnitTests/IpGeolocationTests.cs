using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using ItsNearby.Adapters;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Adapters.Resilience;
using ItsNearby.SharedKernel;
using MaxMind.Db;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// LOC-01.7, 03 §1.7, DEC-013: the fake IP geolocator, and DB-IP Lite read from a test database written by
/// <see cref="MmdbFixture"/> (the API side) and downloaded monthly (the worker side). Each download is one call in
/// <c>external_calls_total</c> (ARC-06.1, ST-082).
/// </summary>
[Collection(IpDatabaseDownloads.Name)]
public sealed class IpGeolocationTests : IDisposable
{
    private const string CityDatabaseType = "DBIP-City-Lite";
    private const string BengaluruAddress = "203.0.113.7";

    /// <summary>Recorded by the race test's lookups when an address is unknown.</summary>
    private const string NoAnswer = "(no answer)";

    private readonly string _directory = Directory.CreateTempSubdirectory("itsnearby-ip-").FullName;
    private readonly ManualClock _clock = new();
    private readonly MetricCapture _metrics = MetricCapture.ForStaticMeter(ExternalCallMetrics.MeterName);

    public void Dispose()
    {
        _metrics.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    private string[] Downloads() => _metrics.All(ExternalCallMetrics.CounterName)
        .Where(call => call.HasTags(("adapter", DbIpDatabaseRefresher.AdapterName)))
        .Select(call => (string)call.Tags["outcome"]!).ToArray();

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.5")]
    [InlineData("172.31.255.1")]
    [InlineData("192.168.1.1")]
    [InlineData("::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("fe80::1")]
    public async Task The_fake_places_local_and_private_addresses_at_the_bengaluru_centre(string address)
    {
        // 03 §1.7 fake: "maps 127.0.0.1/private ranges to Bengaluru centre".
        var location = await new FakeIpGeolocator().LookupAsync(IPAddress.Parse(address), CancellationToken.None);

        Assert.NotNull(location);
        Assert.Equal("IN", location.CountryCode);
        Assert.Equal("Bengaluru", location.City);
        Assert.Equal(new GeoPoint(12.9716, 77.5946), location.Point);
        Assert.Equal(FakeIpGeolocator.AccuracyKm, location.AccuracyKm);
        Assert.Null(location.Attribution);
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("2001:4860::8888")]
    public async Task The_fake_knows_no_public_address(string address) =>
        Assert.Null(await new FakeIpGeolocator().LookupAsync(IPAddress.Parse(address), CancellationToken.None));

    [Fact]
    public async Task Db_ip_knows_no_address_before_the_first_download()
    {
        using var missingDirectory = GeolocatorFor(Path.Combine(_directory, "not-created"));
        using var emptyDirectory = GeolocatorFor(_directory);

        Assert.Null(await LookupAsync(missingDirectory, BengaluruAddress));
        Assert.Null(await LookupAsync(emptyDirectory, BengaluruAddress));
    }

    [Fact]
    public async Task Db_ip_answers_with_the_country_city_point_and_attribution()
    {
        WriteDatabase("2026-12", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);

        var location = await LookupAsync(geolocator, BengaluruAddress);

        Assert.NotNull(location);
        Assert.Equal("IN", location.CountryCode);
        Assert.Equal("Bengaluru", location.City);
        Assert.Equal(new GeoPoint(12.9719, 77.5937), location.Point);
        Assert.Equal(25, location.AccuracyKm);
        Assert.Equal("IP Geolocation by DB-IP", location.Attribution);
    }

    [Fact]
    public async Task Db_ip_reads_ipv6_addresses_too()
    {
        WriteDatabase("2026-12", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);

        var location = await LookupAsync(geolocator, "2001:db8::42");

        Assert.Equal("Mysuru", location?.City);
        Assert.Equal(new GeoPoint(12.2958, 76.6394), location?.Point);
    }

    [Fact]
    public async Task Db_ip_gives_no_point_when_it_knows_only_the_country_or_half_a_point()
    {
        WriteDatabase("2026-12", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);

        var countryOnly = await LookupAsync(geolocator, "198.51.100.9");
        var latitudeOnly = await LookupAsync(geolocator, "192.0.2.9");

        Assert.Equal("IN", countryOnly?.CountryCode);
        Assert.Null(countryOnly?.City);
        Assert.Null(countryOnly?.Point);
        Assert.Equal("IN", latitudeOnly?.CountryCode);
        Assert.Null(latitudeOnly?.Point);
    }

    [Theory]
    [InlineData("100.64.0.9")]   // a record without a country
    [InlineData("8.8.8.8")]      // no record at all
    public async Task Db_ip_knows_nothing_without_a_country(string address)
    {
        WriteDatabase("2026-12", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);

        Assert.Null(await LookupAsync(geolocator, address));
    }

    [Fact]
    public async Task Db_ip_swaps_in_a_newer_file_at_its_next_check_only()
    {
        WriteDatabase("2026-11", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);
        var november = await LookupAsync(geolocator, BengaluruAddress);

        WriteDatabase("2026-12", "Bangalore");
        _clock.Advance(TimeSpan.FromMinutes(59));
        var beforeTheCheck = await LookupAsync(geolocator, BengaluruAddress);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var afterTheCheck = await LookupAsync(geolocator, BengaluruAddress);
        _clock.Advance(TimeSpan.FromMinutes(60));
        var unchanged = await LookupAsync(geolocator, BengaluruAddress);

        Assert.Equal("Bengaluru", november?.City);
        Assert.Equal("Bengaluru", beforeTheCheck?.City);
        Assert.Equal("Bangalore", afterTheCheck?.City);
        Assert.Equal("Bangalore", unchanged?.City);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 3 })]   // not a database: InvalidDatabaseException
    [InlineData(new byte[0])]              // empty: memory-mapping it throws ArgumentException
    public async Task Db_ip_keeps_answering_from_its_file_when_a_newer_one_is_unusable(byte[] newerFile)
    {
        WriteDatabase("2026-11", "Bengaluru");
        using var geolocator = GeolocatorFor(_directory);
        await LookupAsync(geolocator, BengaluruAddress);

        await File.WriteAllBytesAsync(FileFor("2026-12"), newerFile);
        _clock.Advance(TimeSpan.FromMinutes(60));

        Assert.Equal("Bengaluru", (await LookupAsync(geolocator, BengaluruAddress))?.City);
    }

    [Fact]
    public async Task A_lookup_never_waits_for_another_lookup_that_is_loading_a_newer_file()
    {
        // CS-44: the check's file I/O runs under the reload gate, which lookups only try. The logger holds the
        // loading lookup inside the gate (it logs "loaded" there), after the swap.
        WriteDatabase("2026-11", "Bengaluru");
        using var logger = new RecordingLogger();
        using var geolocator = GeolocatorFor(_directory, logger);
        await LookupAsync(geolocator, BengaluruAddress);
        WriteDatabase("2026-12", "Bangalore");
        _clock.Advance(TimeSpan.FromMinutes(60));
        logger.HoldNextLoad();

        var loadingLookup = Task.Run(() => LookupAsync(geolocator, BengaluruAddress));
        IpLocation? otherLookup;
        try
        {
            await logger.LoadReached.WaitAsync(TimeSpan.FromSeconds(10));
            _clock.Advance(TimeSpan.FromMinutes(60));
            // Its own thread: a lookup that waited for the gate would block here until the logger lets go (60 s),
            // so the 10-second limit fails the test instead of only slowing it down.
            otherLookup = await Task.Run(() => LookupAsync(geolocator, BengaluruAddress))
                .WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            logger.ReleaseLoad();
        }

        Assert.Equal("Bangalore", otherLookup?.City);
        Assert.Equal("Bangalore", (await loadingLookup)?.City);
    }

    [Fact]
    public async Task Lookups_racing_file_swaps_always_answer_from_a_whole_file()
    {
        // CS-48: readers are swapped and the previous one disposed while lookups run on other threads. Every answer
        // must come from one of the files, and no lookup may see a disposed reader.
        WriteDatabase("2026-01", "City 1");
        using var geolocator = GeolocatorFor(_directory);
        await LookupAsync(geolocator, BengaluruAddress);
        using var stop = new CancellationTokenSource();
        var cities = new ConcurrentDictionary<string, byte>();
        var lookups = StartLookups(geolocator, cities, stop.Token);
        try
        {
            // Wait until a lookup has answered from file 1. On a slow runner no lookup thread may have run yet when
            // the clock moves; the first lookup would then load file 2 and none would answer "City 1".
            await WaitForCityAsync(cities, lookups, "City 1");
            for (var month = 2; month <= 12; month++)
            {
                WriteDatabase($"2026-{month:00}", $"City {month}");
                _clock.Advance(TimeSpan.FromMinutes(60));
                await WaitForCityAsync(cities, lookups, $"City {month}");
            }
        }
        finally
        {
            await StopLookupsAsync(stop, lookups);
        }
        // Rethrows what StopLookupsAsync suppressed: a lookup that failed after the last wait.
        await Task.WhenAll(lookups);

        // A lookup that answered nothing would have added NoAnswer.
        Assert.Equal(Enumerable.Range(1, 12).Select(month => $"City {month}").Order(StringComparer.Ordinal),
            cities.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_disposed_geolocator_opens_no_file_and_may_be_disposed_again()
    {
        // CS-40, CS-45: no check runs after disposal, so no reader is opened to leak. The newer file is unusable,
        // so a check that ran anyway would log a warning.
        WriteDatabase("2026-11", "Bengaluru");
        using var logger = new RecordingLogger();
        var geolocator = GeolocatorFor(_directory, logger);
        await LookupAsync(geolocator, BengaluruAddress);
        await File.WriteAllBytesAsync(FileFor("2026-12"), []);

        geolocator.Dispose();
        geolocator.Dispose();
        _clock.Advance(TimeSpan.FromMinutes(60));

        await Assert.ThrowsAsync<ObjectDisposedException>(() => LookupAsync(geolocator, BengaluruAddress));
        Assert.Equal(["IP database dbip-city-lite-2026-11.mmdb loaded"], logger.Messages);
    }

    [Fact]
    public async Task The_refresher_downloads_the_months_file_once_it_is_published()
    {
        var server = new StubServer(HttpStatusCode.OK, Gzipped(Database(CityDatabaseType, "Bengaluru")));
        var refresher = RefresherFor(server, _directory);

        var isFirstDownload = await refresher.RefreshAsync(CancellationToken.None);
        var isSecondDownload = await refresher.RefreshAsync(CancellationToken.None);

        Assert.True(isFirstDownload);
        Assert.False(isSecondDownload);
        Assert.Equal(["https://download.db-ip.com/free/dbip-city-lite-2026-12.mmdb.gz"], server.RequestedUrls);
        Assert.Equal(["dbip-city-lite-2026-12.mmdb"], FileNames());
        Assert.Equal([ExternalCallOutcomes.Success], Downloads());
        using var geolocator = GeolocatorFor(_directory);
        Assert.Equal("Bengaluru", (await LookupAsync(geolocator, BengaluruAddress))?.City);
    }

    [Fact]
    public async Task The_refresher_waits_while_the_month_is_not_published()
    {
        var directory = Path.Combine(_directory, "ip");
        var refresher = RefresherFor(new StubServer(HttpStatusCode.NotFound, []), directory);

        Assert.False(await refresher.RefreshAsync(CancellationToken.None));
        Assert.False(Directory.Exists(directory));
        Assert.Equal([ExternalCallOutcomes.Success], Downloads()); // a 404 is DB-IP's answer
    }

    [Fact]
    public async Task The_refresher_fails_on_a_server_error_so_the_job_is_retried()
    {
        var refresher = RefresherFor(new StubServer(HttpStatusCode.ServiceUnavailable, []), _directory);

        await Assert.ThrowsAsync<HttpRequestException>(() => refresher.RefreshAsync(CancellationToken.None));
        Assert.Empty(FileNames());
        Assert.Equal([ExternalCallOutcomes.Failure], Downloads());
    }

    [Fact]
    public async Task The_refresher_refuses_a_database_that_is_not_a_city_database()
    {
        var server = new StubServer(HttpStatusCode.OK, Gzipped(Database("DBIP-Country-Lite", "Bengaluru")));
        var refresher = RefresherFor(server, _directory);

        var exception = await Assert.ThrowsAsync<InvalidDatabaseException>(
            () => refresher.RefreshAsync(CancellationToken.None));

        Assert.Contains("DBIP-Country-Lite", exception.Message);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task The_refresher_gives_up_when_the_download_stalls()
    {
        // ARC-04.6, ARC-06: the deadline covers the body too, so a stalled download frees the job slot in time.
        var server = new StubServer(HttpStatusCode.OK, []) { IsBodyStalled = true };
        var refresher = RefresherFor(server, _directory, new DbIpOptions
        {
            DatabaseDirectory = _directory,
            DownloadTimeoutSeconds = 1
        });

        await Assert.ThrowsAsync<TimeoutException>(() => refresher.RefreshAsync(CancellationToken.None));
        Assert.Empty(FileNames());
        Assert.Equal([ExternalCallOutcomes.Timeout], Downloads());
    }

    [Fact]
    public async Task A_worker_shutting_down_cancels_the_download_without_calling_it_a_timeout()
    {
        var refresher = RefresherFor(new StubServer(HttpStatusCode.OK, []) { IsBodyStalled = true }, _directory);
        using var shutdown = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresher.RefreshAsync(shutdown.Token));
        Assert.Empty(FileNames());
        Assert.Empty(Downloads());
    }

    [Fact]
    public async Task Two_refreshes_at_once_leave_one_whole_file()
    {
        // CS-46, CS-48: an expired lease lets a second worker run the same job. Both download (the server answers
        // only once both have asked). On Windows the move refuses atomically, so the second to finish is dropped; on
        // Linux both may rename. Either way the month's file is one whole, checked file. The next test drops the
        // second attempt deterministically, on both systems.
        var server = new StubServer(HttpStatusCode.OK, Gzipped(Database(CityDatabaseType, "Bengaluru")))
        {
            RequestsBeforeAnswering = 2
        };
        var first = RefresherFor(server, _directory);
        var second = RefresherFor(server, _directory);

        var downloads = await Task.WhenAll(Task.Run(() => first.RefreshAsync(CancellationToken.None)),
            Task.Run(() => second.RefreshAsync(CancellationToken.None)));

        Assert.Contains(true, downloads);
        if (OperatingSystem.IsWindows()) Assert.Equal([false, true], downloads.Order());
        Assert.Equal(2, server.RequestedUrls.Count);
        Assert.Equal(["dbip-city-lite-2026-12.mmdb"], FileNames());
        using var geolocator = GeolocatorFor(_directory);
        Assert.Equal("Bengaluru", (await LookupAsync(geolocator, BengaluruAddress))?.City);
    }

    [Fact]
    public async Task A_refresh_finishing_after_another_attempt_keeps_that_attempts_file()
    {
        // CS-46, CS-48: another attempt put the month's file in place while this one was downloading. This one
        // never overwrites it (it is already whole and checked) and leaves no partial file.
        var server = new StubServer(HttpStatusCode.OK, Gzipped(Database(CityDatabaseType, "Bengaluru")))
        {
            BeforeAnswering = () => WriteDatabase("2026-12", "Bengaluru, other attempt")
        };
        var refresher = RefresherFor(server, _directory);

        var isDownloaded = await refresher.RefreshAsync(CancellationToken.None);

        Assert.False(isDownloaded);
        Assert.Equal(["dbip-city-lite-2026-12.mmdb"], FileNames());
        using var geolocator = GeolocatorFor(_directory);
        Assert.Equal("Bengaluru, other attempt", (await LookupAsync(geolocator, BengaluruAddress))?.City);
    }

    [Fact]
    public async Task The_refresher_deletes_partial_files_a_crashed_attempt_left_behind()
    {
        // A day-old partial file belongs to no running attempt: every attempt ends within the download timeout.
        await File.WriteAllBytesAsync(FileFor("2026-12"), [0]);
        var abandoned = Path.Combine(_directory, "dbip-city-lite-2026-12.mmdb.0a1b.download");
        var recent = Path.Combine(_directory, "dbip-city-lite-2026-12.mmdb.2c3d.download");
        foreach (var (partialFile, age) in new[]
                 {
                     (abandoned, TimeSpan.FromHours(25)), (recent, TimeSpan.FromHours(23))
                 })
        {
            await File.WriteAllBytesAsync(partialFile, [0]);
            File.SetLastWriteTimeUtc(partialFile, (_clock.UtcNow - age).UtcDateTime);
        }

        await RefresherFor(new StubServer(HttpStatusCode.OK, []), _directory).RefreshAsync(CancellationToken.None);

        Assert.Equal(["dbip-city-lite-2026-12.mmdb", "dbip-city-lite-2026-12.mmdb.2c3d.download"], FileNames());
    }

    [Fact]
    public async Task The_refresher_keeps_only_the_newest_files()
    {
        foreach (var month in new[] { "2026-09", "2026-10", "2026-11" })
            await File.WriteAllBytesAsync(FileFor(month), [0]);
        var server = new StubServer(HttpStatusCode.OK, Gzipped(Database(CityDatabaseType, "Bengaluru")));

        await RefresherFor(server, _directory).RefreshAsync(CancellationToken.None);

        Assert.Equal(["dbip-city-lite-2026-11.mmdb", "dbip-city-lite-2026-12.mmdb"], FileNames());
    }

    [Fact]
    public void The_month_of_a_file_is_the_utc_month()
    {
        var options = new DbIpOptions { DatabaseDirectory = _directory };
        var firstOfDecemberInIndia = new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.FromHours(5.5));

        Assert.Equal("dbip-city-lite-2026-11.mmdb", options.FileNameFor(firstOfDecemberInIndia));
        Assert.Equal("https://download.db-ip.com/free/dbip-city-lite-2026-11.mmdb.gz",
            options.DownloadUrlFor(firstOfDecemberInIndia));
    }

    [Fact]
    public void Options_are_read_from_configuration()
    {
        var options = DbIpOptions.From(Configuration(new()
        {
            ["Adapters:IpGeolocator:DatabaseDirectory"] = _directory,
            ["Adapters:IpGeolocator:ReloadCheckMinutes"] = "15"
        }));

        Assert.Equal(_directory, options.DatabaseDirectory);
        Assert.Equal(15, options.ReloadCheckMinutes);
        Assert.Equal(2, options.KeptFileCount);
    }

    [Theory]
    [InlineData("DatabaseDirectory", " ")]
    [InlineData("DownloadUrlFormat", "https://download.db-ip.com/free/latest.mmdb.gz")]
    [InlineData("ReloadCheckMinutes", "0")]
    [InlineData("DownloadTimeoutSeconds", "0")]
    [InlineData("KeptFileCount", "0")]
    [InlineData("CityAccuracyKm", "0")]
    public void Unusable_options_fail_at_startup(string setting, string value)
    {
        var configuration = Configuration(new()
        {
            ["Adapters:IpGeolocator:DatabaseDirectory"] = _directory,
            [$"Adapters:IpGeolocator:{setting}"] = value
        });

        var exception = Assert.Throws<InvalidOperationException>(() => DbIpOptions.From(configuration));

        Assert.Contains("Adapters:IpGeolocator", exception.Message);
    }

    private DbIpGeolocator GeolocatorFor(string directory, ILogger<DbIpGeolocator>? logger = null) =>
        new(new DbIpOptions { DatabaseDirectory = directory }, _clock, logger ?? NullLogger<DbIpGeolocator>.Instance);

    private DbIpDatabaseRefresher RefresherFor(StubServer server, string directory, DbIpOptions? options = null) =>
        new(new StubHttpClientFactory(server), options ?? new DbIpOptions { DatabaseDirectory = directory }, _clock,
            NullLogger<DbIpDatabaseRefresher>.Instance);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The condition never held.");
            await Task.Delay(TimeSpan.FromMilliseconds(5));
        }
    }

    /// <summary>
    /// Four lookups running until stopped, recording each city (or NoAnswer). A lookup completes synchronously, so
    /// each loop yields its thread after every lookup: otherwise the four pin pool threads for the whole test and
    /// starve the tests running beside it (ST-032: a warm-up test's 1 s retry passed its 10 s timeout in CI).
    /// </summary>
    private static List<Task> StartLookups(IIpGeolocator geolocator, ConcurrentDictionary<string, byte> cities,
        CancellationToken stop) =>
    [
        .. Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                cities.TryAdd((await LookupAsync(geolocator, BengaluruAddress))?.City ?? NoAnswer, 0);
                await Task.Yield();
            }
        }))
    ];

    /// <summary>
    /// Waits until a lookup has answered <paramref name="city"/>. The lookups end only when stopped, so one that has
    /// ended failed, and its own exception fails the test at once; otherwise it would surface only at the end, or as a
    /// bare timeout once every lookup had failed.
    /// </summary>
    private static async Task WaitForCityAsync(IReadOnlyDictionary<string, byte> cities, IReadOnlyList<Task> lookups,
        string city)
    {
        await WaitUntilAsync(() => cities.ContainsKey(city) || lookups.Any(lookup => lookup.IsCompleted));
        await Task.WhenAll(lookups.Where(lookup => lookup.IsCompleted));
    }

    /// <summary>
    /// CS-41: stops the lookups before the geolocator is disposed under them. Bounded, and never throws, so it can't
    /// replace an exception already failing the test.
    /// </summary>
    private static async Task StopLookupsAsync(CancellationTokenSource stop, IReadOnlyList<Task> lookups)
    {
        await stop.CancelAsync();
        await Task.WhenAll(lookups).WaitAsync(TimeSpan.FromSeconds(10))
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private static Task<IpLocation?> LookupAsync(IIpGeolocator geolocator, string address) =>
        geolocator.LookupAsync(IPAddress.Parse(address), CancellationToken.None);

    private void WriteDatabase(string month, string bengaluruCityName) =>
        File.WriteAllBytes(FileFor(month), Database(CityDatabaseType, bengaluruCityName));

    private string FileFor(string month) => Path.Combine(_directory, $"dbip-city-lite-{month}.mmdb");

    private List<string> FileNames() =>
        [.. Directory.GetFiles(_directory).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];

    /// <summary>Test networks (RFC 5737, RFC 3849) with DB-IP City Lite records, some of them incomplete.</summary>
    private static byte[] Database(string databaseType, string bengaluruCityName) =>
        MmdbFixture.Build(databaseType,
        [
            ("203.0.113.0/24", CityRecord(bengaluruCityName, 12.9719, 77.5937)),
            ("2001:db8::/32", CityRecord("Mysuru", 12.2958, 76.6394)),
            ("198.51.100.0/24", new() { ["country"] = Map(("iso_code", "IN")) }),
            ("192.0.2.0/24", new()
            {
                ["country"] = Map(("iso_code", "IN")), ["location"] = Map(("latitude", 12.9))
            }),
            ("100.64.0.0/24", new() { ["city"] = Map(("names", Map(("en", "Nowhere")))) })
        ]);

    private static Dictionary<string, object> CityRecord(string city, double latitude, double longitude) => new()
    {
        ["city"] = Map(("names", Map(("en", city)))),
        ["country"] = Map(("iso_code", "IN"), ("names", Map(("en", "India")))),
        ["location"] = Map(("latitude", latitude), ("longitude", longitude))
    };

    private static Dictionary<string, object> Map(params (string Key, object Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    private static byte[] Gzipped(byte[] bytes)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest))
            gzip.Write(bytes);
        return compressed.ToArray();
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    /// <summary>Read and advanced from several threads in the race tests, so its ticks change atomically.</summary>
    private sealed class ManualClock : IClock
    {
        private long _utcTicks = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero).UtcTicks;

        public DateTimeOffset UtcNow => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

        public void Advance(TimeSpan duration) => Interlocked.Add(ref _utcTicks, duration.Ticks);
    }

    /// <summary>
    /// Answers every request with one status and body, and records the addresses asked for. It can hold every answer
    /// until a number of requests have arrived, run an action just before answering, and send a body that never ends.
    /// </summary>
    private sealed class StubServer(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        private readonly TaskCompletionSource _allRequestsArrived =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentQueue<string> _requestedUrls = new();

        /// <summary>Every answer waits until this many requests have arrived.</summary>
        public int RequestsBeforeAnswering { get; init; } = 1;

        /// <summary>The body never ends (a stalled download).</summary>
        public bool IsBodyStalled { get; init; }

        /// <summary>Runs just before each answer.</summary>
        public Action? BeforeAnswering { get; init; }

        public List<string> RequestedUrls => [.. _requestedUrls];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            _requestedUrls.Enqueue(request.RequestUri!.ToString());
            if (_requestedUrls.Count >= RequestsBeforeAnswering) _allRequestsArrived.TrySetResult();
            await _allRequestsArrived.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            BeforeAnswering?.Invoke();
            return new HttpResponseMessage(status)
            {
                Content = IsBodyStalled ? new StreamContent(new StalledStream()) : new ByteArrayContent(body)
            };
        }
    }

    /// <summary>A response body whose next bytes never arrive.</summary>
    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Hands out clients on the stub server; the refresher disposes each, the handler stays.</summary>
    private sealed class StubHttpClientFactory(HttpMessageHandler server) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(server, disposeHandler: false);
    }

    /// <summary>
    /// Records every message. Once armed, it also holds the lookup that logs "IP database … loaded" inside the reload
    /// gate until released (at most 60 s, longer than any test waits).
    /// </summary>
    private sealed class RecordingLogger : ILogger<DbIpGeolocator>, IDisposable
    {
        private readonly TaskCompletionSource _loadReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _release = new(initialState: true);
        private readonly ConcurrentQueue<string> _messages = new();

        public Task LoadReached => _loadReached.Task;

        public List<string> Messages => [.. _messages];

        public void HoldNextLoad() => _release.Reset();

        public void ReleaseLoad() => _release.Set();

        public void Dispose() => _release.Dispose();

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            _messages.Enqueue(message);
            if (_release.IsSet || !message.EndsWith(" loaded", StringComparison.Ordinal)) return;
            _loadReached.TrySetResult();
            _release.Wait(TimeSpan.FromSeconds(60));
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    }
}
