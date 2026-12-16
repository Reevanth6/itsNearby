using System.Globalization;
using ItsNearby.Adapters.Resilience;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Adapters.Photon;

/// <summary>
/// Our self-hosted Photon over OpenStreetMap (ADR-06, DEC-046; ST-051 design §14). ST-084 deploys it with the India
/// extract and sets <see cref="BaseUrl"/>. Every value is a provisional build default, set in
/// "Adapters:Geocoder:Photon".
/// </summary>
public sealed class PhotonOptions
{
    public const string Section = "Adapters:Geocoder:Photon";
    public const string ProviderName = "Photon";
    public const string HttpClientName = "Photon";

    /// <summary>The adapter's name in <c>external_calls_total</c>.</summary>
    public const string AdapterName = "geocoder.photon";

    /// <summary>A Photon answer is a few features; anything bigger than this is refused unread (CS-42).</summary>
    public const long MaximumResponseBytes = 1024 * 1024;

    /// <summary>Photon's address, such as http://photon:2322/.</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>
    /// "minLon,minLat,maxLon,maxLat": the BLR service region's extent (migration 0016). Photon is asked for it, and
    /// anything outside it is dropped again here (security review ST-051 S-7).
    /// </summary>
    public string BoundingBox { get; set; } = "77.36,12.74,77.88,13.24";

    /// <summary>How many features to ask for.</summary>
    public int ResultLimit { get; set; } = 5;

    /// <summary>The deadline for one attempt; one retry follows a transient failure.</summary>
    public int TimeoutMilliseconds { get; set; } = 2000;

    /// <summary>Photon gives no score, so the feature's type gives the confidence (design §14).</summary>
    public double HouseConfidence { get; set; } = 0.9;

    public double StreetConfidence { get; set; } = 0.7;

    public double OtherConfidence { get; set; } = 0.4;

    /// <summary>Further attempts after a transient failure (ARC-06).</summary>
    public int Retries { get; set; } = 1;

    /// <summary>Transient failures in a row that open the circuit.</summary>
    public int FailuresToOpen { get; set; } = 5;

    /// <summary>How long an open circuit refuses calls.</summary>
    public int OpenForSeconds { get; set; } = 30;

    public Uri BaseUri => new(BaseUrl.EndsWith('/') ? BaseUrl : BaseUrl + "/");

    public GeoBox Box => GeoBox.Parse(BoundingBox);

    public ExternalCallOptions Calls => new(TimeSpan.FromMilliseconds(TimeoutMilliseconds), Retries,
        FailuresToOpen, TimeSpan.FromSeconds(OpenForSeconds));

    public static PhotonOptions From(IConfiguration configuration)
    {
        var options = new PhotonOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    /// <summary>Fails at startup, not at the first owner's look-up, when a value is unusable.</summary>
    public void EnsureValid()
    {
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseUrl)
            || (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"{Section}:{nameof(BaseUrl)} must be an http(s) address.");
        if (ResultLimit <= 0 || TimeoutMilliseconds <= 0)
            throw new InvalidOperationException($"{Section}: ResultLimit and TimeoutMilliseconds must be positive.");
        if (Retries < 0 || FailuresToOpen <= 0 || OpenForSeconds <= 0)
            throw new InvalidOperationException(
                $"{Section}: Retries can't be negative, and FailuresToOpen and OpenForSeconds must be positive.");
        if (new[] { HouseConfidence, StreetConfidence, OtherConfidence }.Any(value => value is < 0 or > 1))
            throw new InvalidOperationException($"{Section}: the confidences must be between 0 and 1.");
        _ = Box;
    }
}

/// <summary>A longitude and latitude box, in Photon's "minLon,minLat,maxLon,maxLat" order.</summary>
public sealed record GeoBox(double MinLon, double MinLat, double MaxLon, double MaxLat)
{
    public bool Contains(double lat, double lon) => lat >= MinLat && lat <= MaxLat && lon >= MinLon && lon <= MaxLon;

    public override string ToString() => string.Join(",",
        new[] { MinLon, MinLat, MaxLon, MaxLat }.Select(value => value.ToString(CultureInfo.InvariantCulture)));

    public static GeoBox Parse(string text)
    {
        var parts = text.Split(',');
        var values = new double[parts.Length];
        for (var index = 0; index < parts.Length; index++)
            if (!double.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out values[index]))
                throw Invalid();
        if (values.Length != 4 || values[0] >= values[2] || values[1] >= values[3]) throw Invalid();
        return new GeoBox(values[0], values[1], values[2], values[3]);
    }

    private static InvalidOperationException Invalid() => new(
        $"{PhotonOptions.Section}:{nameof(PhotonOptions.BoundingBox)} must be \"minLon,minLat,maxLon,maxLat\".");
}
