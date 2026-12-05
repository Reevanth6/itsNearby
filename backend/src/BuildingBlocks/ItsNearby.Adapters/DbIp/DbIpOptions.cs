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

    /// <summary>The file is about 60 MB compressed.</summary>
    public int DownloadTimeoutSeconds { get; set; } = 600;

    /// <summary>
    /// Files kept after a refresh, newest first: the API may still read the previous month's until its next check.
    /// </summary>
    public int KeptFileCount { get; set; } = 2;

    /// <summary>The database files, in any order; their names sort by month.</summary>
    public string FileSearchPattern => FilePrefix + "*" + FileExtension;

    public static DbIpOptions From(IConfiguration configuration)
    {
        var options = new DbIpOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    public string FileNameFor(DateTimeOffset month) => FilePrefix + MonthOf(month) + FileExtension;

    public string DownloadUrlFor(DateTimeOffset month) =>
        string.Format(CultureInfo.InvariantCulture, DownloadUrlFormat, MonthOf(month));

    /// <summary>Fails at startup, not at the first lookup or download, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (string.IsNullOrWhiteSpace(DatabaseDirectory))
            throw new InvalidOperationException($"{Section}:{nameof(DatabaseDirectory)} is required.");
        if (!DownloadUrlFormat.Contains("{0}", StringComparison.Ordinal))
            throw new InvalidOperationException($"{Section}:{nameof(DownloadUrlFormat)} needs a {{0}} for the month.");
        if (ReloadCheckMinutes <= 0 || DownloadTimeoutSeconds <= 0 || KeptFileCount <= 0)
            throw new InvalidOperationException(
                $"{Section}: ReloadCheckMinutes, DownloadTimeoutSeconds and KeptFileCount must be positive.");
        if (CityAccuracyKm <= 0)
            throw new InvalidOperationException($"{Section}:{nameof(CityAccuracyKm)} must be positive.");
    }

    private static string MonthOf(DateTimeOffset month) =>
        month.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
