using System.Text.Json;
using ItsNearby.Adapters.Resilience;
using ItsNearby.SharedKernel;

namespace ItsNearby.Adapters.Photon;

/// <summary>
/// <see cref="IGeocoder"/> over our own Photon (ADR-06, ADR-13.3: no Google). Asks for the BLR box and drops any
/// feature outside it (security review ST-051 S-7). Calls go through <see cref="ExternalCall"/>: a deadline per
/// attempt, one retry, a circuit breaker and <c>external_calls_total</c> (ARC-06). The query text is an owner's
/// address, so nothing here logs it (ARC-09.1).
/// </summary>
public sealed class PhotonGeocoder(IHttpClientFactory httpClients, PhotonOptions options, IClock clock) : IGeocoder
{
    /// <summary>Photon translates names into these; for any other language it answers in the names' own.</summary>
    private const string English = "en";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ExternalCall calls = new(PhotonOptions.AdapterName, options.Calls, clock);
    private readonly GeoBox box = options.Box;

    public Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct) =>
        calls.RunAsync(attemptCt => SearchAsync(text, lang, attemptCt), ct);

    private async Task<IReadOnlyList<GeocodeResult>> SearchAsync(string text, string lang, CancellationToken ct)
    {
        using var http = httpClients.CreateClient(PhotonOptions.HttpClientName);
        using var response = await http.GetAsync(RequestUri(text, lang), ct);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        var answer = await JsonSerializer.DeserializeAsync<PhotonAnswer>(body, Json, ct)
                     ?? throw new InvalidDataException("Photon answered with an empty body.");
        return (answer.Features ?? []).Select(ResultOf).OfType<GeocodeResult>()
            .Where(result => box.Contains(result.Lat, result.Lon)).ToList();
    }

    private Uri RequestUri(string text, string lang)
    {
        var query = $"api?q={Uri.EscapeDataString(text)}&limit={options.ResultLimit}&bbox={box}";
        if (lang == English) query += "&lang=" + English;
        return new Uri(options.BaseUri, query);
    }

    private GeocodeResult? ResultOf(PhotonFeature feature)
    {
        if (feature.Geometry?.Coordinates is not [var lon, var lat, ..]) return null;
        var properties = feature.Properties;
        var name = properties?.Name ?? properties?.Street ?? "";
        return new GeocodeResult(null, name, lat, lon, ConfidenceOf(properties?.Type));
    }

    private double ConfidenceOf(string? type) => type switch
    {
        "house" => options.HouseConfidence,
        "street" => options.StreetConfidence,
        _ => options.OtherConfidence
    };

    private sealed record PhotonAnswer(IReadOnlyList<PhotonFeature>? Features);

    private sealed record PhotonFeature(PhotonGeometry? Geometry, PhotonProperties? Properties);

    /// <summary>GeoJSON order: longitude, then latitude.</summary>
    private sealed record PhotonGeometry(IReadOnlyList<double>? Coordinates);

    private sealed record PhotonProperties(string? Name, string? Street, string? Type);
}
