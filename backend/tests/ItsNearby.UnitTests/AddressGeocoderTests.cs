using ItsNearby.Adapters;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051: the server's own geocode of a typed address (security review ST-051 S-2; design §13), within the caller's
/// daily limit (01 §4.4; architect review §11).
/// </summary>
public sealed class AddressGeocoderTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    private static readonly LocalityForAddress Koramangala = new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"),
        "Koramangala", 12.9352, 77.6245);

    private static readonly AddressToGeocode ShopAddress = new(Caller, "12, 80 Feet Road", Koramangala, "560034");

    private sealed class ScriptedGeocoder(Func<string, IReadOnlyList<GeocodeResult>> answer) : IGeocoder
    {
        public List<string> Texts { get; } = [];

        public Task<IReadOnlyList<GeocodeResult>> GeocodeAsync(string text, string lang, CancellationToken ct)
        {
            Texts.Add(text);
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(answer(text));
        }
    }

    private sealed class FixedQuota(bool isWithinLimit, int callsLeft = 7) : IGeocodeQuota
    {
        public List<Guid> Takers { get; } = [];

        public Task<GeocodeAllowance> TryTakeAsync(Guid userId, CancellationToken ct)
        {
            Takers.Add(userId);
            return Task.FromResult(new GeocodeAllowance(isWithinLimit, isWithinLimit ? callsLeft : 0));
        }
    }

    private static AddressGeocoder GeocoderOf(IGeocoder geocoder, IGeocodeQuota? quota = null) =>
        new(geocoder, quota ?? new FixedQuota(isWithinLimit: true), NullLogger<AddressGeocoder>.Instance);

    [Fact]
    public async Task A_geocoder_failure_is_logged_by_its_status_never_its_text()
    {
        // ST-082 (security review S-3): the vendor's message can quote the request URL holding the address.
        var geocoder = new ScriptedGeocoder(_ => throw new HttpRequestException(
            "GET http://photon/api?q=12%2C%2080%20Feet%20Road failed", null, System.Net.HttpStatusCode.BadGateway));
        var logger = new MessageLogger<AddressGeocoder>();

        var geocode = await new AddressGeocoder(geocoder, new FixedQuota(isWithinLimit: true), logger)
            .GeocodeAsync(ShopAddress, CancellationToken.None);

        Assert.Equal(AddressGeocode.Unavailable with { CallsLeft = 7 }, geocode);
        Assert.Equal([new LoggedEntry(Microsoft.Extensions.Logging.LogLevel.Warning,
                $"The geocoder failed for locality {Koramangala.Id}: HttpRequestException 502", HasException: false)],
            logger.Entries);
    }

    [Fact]
    public async Task The_address_is_looked_up_with_its_locality_pincode_and_city_and_the_first_answer_wins()
    {
        var geocoder = new ScriptedGeocoder(_ =>
            [new GeocodeResult(null, "80 Feet Road", 12.93, 77.62, 0.9), new GeocodeResult(null, "Other", 1, 2, 0.1)]);
        var quota = new FixedQuota(isWithinLimit: true);

        var geocode = await GeocoderOf(geocoder, quota).GeocodeAsync(ShopAddress, CancellationToken.None);

        Assert.Equal(new AddressGeocode(true, new GeoPoint(12.93, 77.62), Confidence: 0.9, CallsLeft: 7), geocode);
        Assert.Equal("12, 80 Feet Road, Koramangala, 560034, Bengaluru", Assert.Single(geocoder.Texts));
        Assert.Equal(Caller, Assert.Single(quota.Takers));
    }

    [Fact]
    public async Task An_address_without_a_pincode_is_looked_up_without_one()
    {
        var geocoder = new ScriptedGeocoder(_ => []);

        var geocode = await GeocoderOf(geocoder).GeocodeAsync(ShopAddress with { Pincode = null },
            CancellationToken.None);

        Assert.Equal(new AddressGeocode(true, null, CallsLeft: 7), geocode);
        Assert.Equal("12, 80 Feet Road, Koramangala, Bengaluru", Assert.Single(geocoder.Texts));
    }

    [Fact]
    public async Task Past_the_daily_limit_the_geocoder_is_not_called()
    {
        var geocoder = new ScriptedGeocoder(_ => []);

        var geocode = await GeocoderOf(geocoder, new FixedQuota(isWithinLimit: false))
            .GeocodeAsync(ShopAddress, CancellationToken.None);

        Assert.Same(AddressGeocode.OverLimit, geocode);
        Assert.False(geocode.IsAvailable);
        Assert.Empty(geocoder.Texts);
    }

    [Fact]
    public async Task A_failing_geocoder_is_reported_unavailable_not_thrown()
    {
        var geocoder = new ScriptedGeocoder(_ => throw new HttpRequestException("Photon is down"));

        var geocode = await GeocoderOf(geocoder).GeocodeAsync(ShopAddress, CancellationToken.None);

        Assert.Equal(AddressGeocode.Unavailable with { CallsLeft = 7 }, geocode);
        Assert.False(geocode.IsOverLimit);
    }

    [Fact]
    public async Task A_cancelled_request_stays_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GeocoderOf(new ScriptedGeocoder(_ => []))
            .GeocodeAsync(ShopAddress, cancellation.Token));
    }
}
