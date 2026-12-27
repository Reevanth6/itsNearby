using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Adapters.DbIp;

/// <summary>
/// DB-IP IP to City Lite (DEC-013): a free city-level database, published monthly under CC BY 4.0. The worker downloads
/// each month's file into <see cref="DatabaseDirectory"/> (<see cref="DbIpDatabaseRefresher"/>), and the API reads the
/// newest file there (<see cref="DbIpGeolocator"/>), so both must see the same directory (ST-084). Every value is a
/// provisional build default, set in "Adapters:IpGeolocator".
/// </summary>
public sealed class DbIpOptions
{
    public const string Section = "Adapters:IpGeolocator";
    public const string ProviderName = "DbIp";

    /// <summary>The credit CC BY 4.0 asks for wherever a result is used, in DB-IP's wording.</summary>
    public const string Attribution = "IP Geolocation by DB-IP";

    /// <summary>The end of a file still being downloaded; the API never reads these.</summary>
    internal const string PartialFileSuffix = ".download";

    private const string FilePrefix = "dbip-city-lite-";
    private const string FileExtension = ".mmdb";

    /// <summary>Where the monthly files are kept, shared by the worker and the API.</summary>
    public string DatabaseDirectory { get; set; } = "";

    /// <summary>The download address; {0} is the month (yyyy-MM). Gzip-compressed.</summary>
    public string DownloadUrlFormat { get; set; } = "https://download.db-ip.com/free/dbip-city-lite-{0}.mmdb.gz";

    /// <summary>How often the API looks for a newer file.</summary>
    public int ReloadCheckMinutes { get; set; } = 60;

    /// <summary>DB-IP Lite gives no accuracy radius, so a city-level answer is taken to be this good.</summary>
    public double CityAccuracyKm { get; set; } = 25;

    /// <summary>
    /// The whole download, check included, must end within this: about 250 KB/s for the 60 MB file. The worker
    /// refuses to start with a value that doesn't fit inside its job lease (ARC-04.6).
    /// </summary>
    public int DownloadTimeoutSeconds { get; set; } = 240;

    /// <summary>
    /// The largest database a download may unpack to (security scan 2026-12-26): the 2026 file is about 130 MB, and
    /// without a limit a wrong or hostile answer could fill the disk the API also reads from.
    /// </summary>
    public int MaxDatabaseMegabytes { get; set; } = 1024;

    /// <summary>
    /// Files kept after a refresh, newest first: the API may still read the previous month's until its next check.
    /// </summary>
    public int KeptFileCount { get; set; } = 2;

    /// <summary>The database files, in any order; their names sort by month.</summary>
    public string FileSearchPattern => FilePrefix + "*" + FileExtension;

    /// <summary>Files being downloaded, or left behind by an attempt that died.</summary>
    public string PartialFileSearchPattern => FilePrefix + "*" + PartialFileSuffix;

    public static DbIpOptions From(IConfiguration configuration)
    {
        var options = new DbIpOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>The name of the file for the UTC month <paramref name="asOf"/> falls in.</summary>
    public string FileNameFor(DateTimeOffset asOf) => FilePrefix + MonthOf(asOf) + FileExtension;

    public string DownloadUrlFor(DateTimeOffset asOf) =>
        string.Format(CultureInfo.InvariantCulture, DownloadUrlFormat, MonthOf(asOf));

    /// <summary>Fails at startup, not at the first lookup or download, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (string.IsNullOrWhiteSpace(DatabaseDirectory))
            throw new InvalidOperationException($"{Section}:{nameof(DatabaseDirectory)} is required.");
        EnsureValidDownloadAddress();
        if (ReloadCheckMinutes <= 0 || DownloadTimeoutSeconds <= 0 || KeptFileCount <= 0 || MaxDatabaseMegabytes <= 0)
            throw new InvalidOperationException(
                $"{Section}: ReloadCheckMinutes, DownloadTimeoutSeconds, KeptFileCount and MaxDatabaseMegabytes "
                + "must be positive.");
        if (CityAccuracyKm <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(CityAccuracyKm)} must be positive.");
    }

    /// <summary>
    /// The address as it will be asked for, with a month in it: "{{0}}", "{1}" or a brace too many hold the text "{0}"
    /// and would fail at the first download, or ask for the same file each month.
    /// </summary>
    private void EnsureValidDownloadAddress()
    {
        const string Setting = $"{Section}:{nameof(DownloadUrlFormat)}";
        string january, february;
        try
        {
            january = DownloadUrlFor(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            february = DownloadUrlFor(new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"{Setting} takes only a {{0}}, for the month.", exception);
        }
        if (january == february) throw new InvalidOperationException($"{Setting} needs a {{0}} for the month.");
        // The file decides where every guest is taken to be, so it comes over https (or from this machine, in tests).
        if (!Uri.TryCreate(january, UriKind.Absolute, out var address)
            || !(address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
            throw new InvalidOperationException($"{Setting} must be an https address.");
    }

    private static string MonthOf(DateTimeOffset asOf) =>
        asOf.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
