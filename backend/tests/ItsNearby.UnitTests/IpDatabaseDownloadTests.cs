using System.IO.Compression;
using System.Net;
using ItsNearby.Adapters.DbIp;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// Security scan 2026-12-26 (DEC-013): the monthly IP database comes over https and unpacks to no more than a limit.
/// It decides where every guest is taken to be, and it is written to the disk the API reads. The rest of the
/// download is in <see cref="IpGeolocationTests"/>.
/// </summary>
[Collection(IpDatabaseDownloads.Name)]
public sealed class IpDatabaseDownloadTests : IDisposable
{
    private const int Megabyte = 1024 * 1024;
    private const string Setting = "Adapters:IpGeolocator:";

    private readonly string _directory = Directory.CreateTempSubdirectory("itsnearby-ip-limit-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task The_refresher_unpacks_no_more_than_the_limit()
    {
        // A small download can unpack to any size.
        var tooLarge = RefresherFor(new byte[Megabyte + 1]);
        var atTheLimit = RefresherFor(new byte[Megabyte]);

        var refusal = await Assert.ThrowsAsync<InvalidDataException>(
            () => tooLarge.RefreshAsync(CancellationToken.None));
        // A megabyte of nothing is unpacked whole, and then isn't a database.
        var notADatabase = await Record.ExceptionAsync(() => atTheLimit.RefreshAsync(CancellationToken.None));

        Assert.Contains("larger than 1 MB unpacked", refusal.Message);
        Assert.NotNull(notADatabase);
        Assert.IsNotType<InvalidDataException>(notADatabase);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData("DownloadUrlFormat", "http://download.db-ip.com/free/dbip-city-lite-{0}.mmdb.gz")]
    [InlineData("DownloadUrlFormat", "ftp://download.db-ip.com/free/dbip-city-lite-{0}.mmdb.gz")]
    [InlineData("DownloadUrlFormat", "free/dbip-city-lite-{0}.mmdb.gz")]
    // No month gets into these: the first always asks for the same file, the others fail at each download.
    [InlineData("DownloadUrlFormat", "https://download.db-ip.com/free/dbip-city-lite-{{0}}.mmdb.gz")]
    [InlineData("DownloadUrlFormat", "https://download.db-ip.com/free/{0}/dbip-city-lite-{1}.mmdb.gz")]
    [InlineData("DownloadUrlFormat", "https://download.db-ip.com/free/dbip-city-lite-{0}}.mmdb.gz")]
    [InlineData("MaxDatabaseMegabytes", "0")]
    public void An_address_that_is_not_https_or_a_limit_of_nothing_fails_at_startup(string setting, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => OptionsOf((setting, value)));

        Assert.Contains("Adapters:IpGeolocator", exception.Message);
    }

    [Theory]
    [InlineData("https://mirror.example/{0}.mmdb.gz")]
    [InlineData("http://localhost:8080/{0}.mmdb.gz")]
    public void The_database_comes_over_https_or_from_this_machine(string address)
    {
        var options = OptionsOf(("DownloadUrlFormat", address));

        Assert.Equal(address, options.DownloadUrlFormat);
        Assert.Equal(1024, options.MaxDatabaseMegabytes);
    }

    private DbIpOptions OptionsOf((string Name, string Value) setting) =>
        DbIpOptions.From(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [Setting + "DatabaseDirectory"] = _directory,
            [Setting + setting.Name] = setting.Value
        }).Build());

    private DbIpDatabaseRefresher RefresherFor(byte[] unpacked) => new(new OneFile(Gzipped(unpacked)),
        new DbIpOptions { DatabaseDirectory = _directory, MaxDatabaseMegabytes = 1 }, new SystemClock(),
        NullLogger<DbIpDatabaseRefresher>.Instance);

    private static byte[] Gzipped(byte[] bytes)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest))
            gzip.Write(bytes);
        return compressed.ToArray();
    }

    /// <summary>A server with one file, whatever is asked for.</summary>
    private sealed class OneFile(byte[] body) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}

/// <summary>
/// The test classes that download an IP database, one class at a time: every download is counted on one meter of the
/// process (<c>external_calls_total</c>), which <see cref="IpGeolocationTests"/> reads, so a download made by
/// another class meanwhile was counted in its tests (CI, 2026-12-26).
/// </summary>
[CollectionDefinition(Name)]
public sealed class IpDatabaseDownloads
{
    public const string Name = "IP database downloads";
}
