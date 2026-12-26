using System.Net;
using System.Text;
using System.Text.Json;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Photon;
using ItsNearby.Adapters.Resilience;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.UnitTests;

/// <summary>ST-051 slice 2 (design §14; ADR-06, DEC-046; security review ST-051 S-7): the Photon adapter.</summary>
public sealed class PhotonGeocoderTests
{
    private const string BaseUrl = "http://photon:2322";

    /// <summary>Answers each request with the next scripted response, and keeps the addresses asked for.</summary>
    private sealed class ScriptedPhoton(params Func<HttpResponseMessage>[] answers)
        : HttpMessageHandler, IHttpClientFactory
    {
        private int next;

        public List<Uri> Requests { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(answers[Math.Min(next++, answers.Length - 1)]());
        }
    }

    private static Func<HttpResponseMessage> Json(string body) => () => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static Func<HttpResponseMessage> Status(HttpStatusCode status) => () => new HttpResponseMessage(status);

    private static string Feature(double lon, double lat, string? type, string? name = "12, 80 Feet Road",
        string? street = null) =>
        JsonSerializer.Serialize(new
        {
            type = "Feature",
            geometry = new { type = "Point", coordinates = new[] { lon, lat } },
            properties = new { name, street, type }
        });

    private static string Features(params string[] features) =>
        $$"""{"type":"FeatureCollection","features":[{{string.Join(",", features)}}]}""";

    private static PhotonOptions Options(Action<PhotonOptions>? change = null)
    {
        var options = new PhotonOptions { BaseUrl = BaseUrl };
        change?.Invoke(options);
        options.EnsureValid();
        return options;
    }

    private static PhotonGeocoder GeocoderOf(ScriptedPhoton photon, PhotonOptions? options = null) =>
        new(photon, options ?? Options(), new SystemClock());

    [Fact]
    public async Task Features_become_results_with_a_confidence_from_their_type()
    {
        var photon = new ScriptedPhoton(Json(Features(
            Feature(77.6248, 12.9355, "house"),
            Feature(77.6250, 12.9360, "street", name: null, street: "80 Feet Road"),
            Feature(77.6245, 12.9352, "locality", name: "Koramangala"),
            Feature(77.6245, 12.9352, null, name: null),
            """{"type":"Feature","geometry":{"type":"Point","coordinates":[77.6245,12.9352]}}""")));

        var results = await GeocoderOf(photon).GeocodeAsync("12, 80 Feet Road", "en", CancellationToken.None);

        Assert.Equal(new[] { 0.9, 0.7, 0.4, 0.4, 0.4 }, results.Select(result => result.Confidence));
        Assert.Equal(new[] { "12, 80 Feet Road", "80 Feet Road", "Koramangala", "", "" },
            results.Select(result => result.Name));
        Assert.Equal((12.9355, 77.6248), (results[0].Lat, results[0].Lon));
        Assert.All(results, result => Assert.Null(result.LocalityId));
    }

    [Fact]
    public async Task Features_outside_the_box_or_without_a_point_are_dropped()
    {
        // S-7: Photon is asked for the BLR box, and what lies outside it is dropped again here.
        var photon = new ScriptedPhoton(Json(Features(
            Feature(72.8777, 19.0760, "house"),
            """{"type":"Feature","geometry":{"type":"Point","coordinates":[77.6]},"properties":{"type":"house"}}""",
            """{"type":"Feature","properties":{"type":"house"}}""",
            Feature(77.6248, 12.9355, "house"))));

        var results = await GeocoderOf(photon).GeocodeAsync("12, 80 Feet Road", "en", CancellationToken.None);

        Assert.Equal((12.9355, 77.6248), (Assert.Single(results).Lat, results[0].Lon));
    }

    [Theory]
    [InlineData("""{"type":"FeatureCollection"}""")]
    [InlineData("""{"type":"FeatureCollection","features":[]}""")]
    public async Task An_answer_with_no_features_is_no_result(string body)
    {
        var results = await GeocoderOf(new ScriptedPhoton(Json(body)))
            .GeocodeAsync("nowhere", "en", CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task The_request_asks_for_the_text_the_limit_the_box_and_english()
    {
        var photon = new ScriptedPhoton(Json(Features()));

        await GeocoderOf(photon).GeocodeAsync("12, 80 Feet Road & Co", "en", CancellationToken.None);
        await GeocoderOf(photon).GeocodeAsync("ಕೋರಮಂಗಲ", "kn", CancellationToken.None);

        Assert.Equal(
            "http://photon:2322/api?q=12%2C%2080%20Feet%20Road%20%26%20Co&limit=5&bbox=77.36,12.74,77.88,13.24&lang=en",
            photon.Requests[0].AbsoluteUri);
        // Photon names places in English or in their own language; for Kannada the names' own are wanted.
        Assert.DoesNotContain("lang=", photon.Requests[1].Query);
    }

    [Fact]
    public async Task A_server_error_is_tried_once_more()
    {
        var photon = new ScriptedPhoton(Status(HttpStatusCode.BadGateway),
            Json(Features(Feature(77.6, 12.9, "house"))));

        var results = await GeocoderOf(photon).GeocodeAsync("12, 80 Feet Road", "en", CancellationToken.None);

        Assert.Single(results);
        Assert.Equal(2, photon.Requests.Count);
    }

    [Fact]
    public async Task A_refused_request_or_an_empty_body_fails_without_a_retry()
    {
        var refused = new ScriptedPhoton(Status(HttpStatusCode.BadRequest));
        var empty = new ScriptedPhoton(Json("null"));

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            GeocoderOf(refused).GeocodeAsync("x", "en", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            GeocoderOf(empty).GeocodeAsync("x", "en", CancellationToken.None));

        Assert.Single(refused.Requests);
        Assert.Single(empty.Requests);
    }

    [Fact]
    public void Options_come_from_configuration_with_a_slash_on_the_base_url()
    {
        var options = PhotonOptions.From(Configuration(new()
        {
            ["Adapters:Geocoder:Photon:BaseUrl"] = BaseUrl,
            ["Adapters:Geocoder:Photon:TimeoutMilliseconds"] = "1500",
            ["Adapters:Geocoder:Photon:Retries"] = "0",
            ["Adapters:Geocoder:Photon:FailuresToOpen"] = "8",
            ["Adapters:Geocoder:Photon:OpenForSeconds"] = "45"
        }));

        Assert.Equal(new Uri("http://photon:2322/"), options.BaseUri);
        Assert.Equal(new Uri("http://photon:2322/"), Options(o => o.BaseUrl = "http://photon:2322/").BaseUri);
        Assert.Equal(new ExternalCallOptions(TimeSpan.FromMilliseconds(1500), Retries: 0, FailuresToOpen: 8,
            OpenFor: TimeSpan.FromSeconds(45)), options.Calls);
        Assert.Equal(new ExternalCallOptions(TimeSpan.FromSeconds(2), Retries: 1, FailuresToOpen: 5,
            OpenFor: TimeSpan.FromSeconds(30)), Options().Calls);
        Assert.Equal(new GeoBox(77.36, 12.74, 77.88, 13.24), options.Box);
        Assert.Equal("77.36,12.74,77.88,13.24", options.Box.ToString());
    }

    [Theory]
    [InlineData("BaseUrl", "")]
    [InlineData("BaseUrl", "photon:2322")]
    [InlineData("BaseUrl", "ftp://photon")]
    [InlineData("ResultLimit", "0")]
    [InlineData("TimeoutMilliseconds", "0")]
    [InlineData("Retries", "-1")]
    [InlineData("FailuresToOpen", "0")]
    [InlineData("OpenForSeconds", "0")]
    [InlineData("HouseConfidence", "1.5")]
    [InlineData("StreetConfidence", "-0.1")]
    [InlineData("OtherConfidence", "2")]
    [InlineData("BoundingBox", "77.36,12.74,77.88")]
    [InlineData("BoundingBox", "77.36,12.74,77.88,north")]
    [InlineData("BoundingBox", "77.88,12.74,77.36,13.24")]
    [InlineData("BoundingBox", "77.36,13.24,77.88,12.74")]
    public void Unusable_options_stop_startup(string key, string value)
    {
        var settings = new Dictionary<string, string?> { ["Adapters:Geocoder:Photon:BaseUrl"] = BaseUrl };
        settings[$"Adapters:Geocoder:Photon:{key}"] = value;

        Assert.Throws<InvalidOperationException>(() => PhotonOptions.From(Configuration(settings)));
    }

    [Theory]
    [InlineData(12.74, 77.36, true)]
    [InlineData(13.24, 77.88, true)]
    [InlineData(12.73, 77.6, false)]
    [InlineData(13.25, 77.6, false)]
    [InlineData(12.9, 77.35, false)]
    [InlineData(12.9, 77.89, false)]
    public void The_box_holds_its_edges(double lat, double lon, bool isInside)
    {
        Assert.Equal(isInside, new GeoBox(77.36, 12.74, 77.88, 13.24).Contains(lat, lon));
    }

    [Fact]
    public void Photon_is_the_geocoder_when_configured()
    {
        // DEC-046: ST-084 sets the provider in each deployed environment.
        var configuration = Configuration(new()
        {
            ["Adapters:AllowFakes"] = "true",
            ["Adapters:Geocoder:Provider"] = "Photon",
            ["Adapters:Geocoder:Photon:BaseUrl"] = BaseUrl
        });
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(new SystemClock());

        services.AddItsNearbyAdapters(configuration, new TestHostEnvironment(Environments.Staging));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<PhotonGeocoder>(provider.GetRequiredService<IGeocoder>());
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(PhotonOptions.HttpClientName);
        Assert.Equal(new Uri("http://photon:2322/"), client.BaseAddress);
        Assert.Equal(PhotonOptions.MaximumResponseBytes, client.MaxResponseContentBufferSize);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}
