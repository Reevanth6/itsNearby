using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.SharedKernel;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-021: locality search on the gazetteer (API-20.7), reverse geocoding with the outside-Bengaluru check (API-20.8,
/// LOC-01.6) and the web approximate area from the request's IP address (LOC-01.7, DEC-014).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LocationApiTests(PostgresFixture database)
{
    private const string PolygonTestId = "0193a000-0000-7000-8fff-000000000001";
    private const string KoramangalaId = "0193a000-0000-7000-8000-000000000002";
    private const string DbIpAttribution = "IP Geolocation by DB-IP";
    private static readonly GeoPoint Koramangala = new(12.9352, 77.6245);
    private static readonly GeoPoint Mysuru = new(12.2958, 76.6394);
    private static readonly GeoPoint Hosur = new(12.7409, 77.8253);

    [Theory]
    [InlineData("kormangala", "en", "Koramangala")]   // 0004's misspelling alias
    [InlineData("malleswaram", "en", "Malleshwaram")] // OSM's spelling, now an alias
    [InlineData("kora", "en", "Koramangala")]         // a priority neighbourhood before the village Koralur
    [InlineData("hal", "en", "Halasuru")]             // a suburb before "HAL Township"
    [InlineData("koramangla", "en", "Koramangala")]   // a typo no alias holds
    [InlineData("ಜಯನಗರ", "kn", "ಜಯನಗರ")]
    public async Task Locality_search_puts_the_likeliest_place_first(string query, string lang, string expected)
    {
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/localities?q={Uri.EscapeDataString(query)}&lang={lang}"));

        Assert.Equal(expected, items[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task An_empty_locality_search_lists_the_priority_neighbourhoods_first()
    {
        // OD-02's five priority neighbourhoods, then the broadest places.
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient().GetAsync("/v1/localities"));

        Assert.Equal(20, items.Count);
        Assert.Equal(["HSR Layout", "Indiranagar", "Jayanagar", "Koramangala", "Whitefield"],
            items.Take(5).Select(item => item.GetProperty("name").GetString()));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    public async Task Wildcards_in_a_locality_search_match_only_themselves(string query)
    {
        // No locality name has a "%" or "_"; as ILIKE wildcards they matched every locality.
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/localities?q={Uri.EscapeDataString(query)}"));

        Assert.Empty(items);
    }

    [Theory]
    [InlineData("en", new[] { "Marathahalli", "Nagarabhavi", "Vijaya Nagar", "Whitefield", "Yelahanka" })]
    [InlineData("kn", new[] { "ನಾಗರಭಾವಿ", "ಮಾರತಹಳ್ಳಿ", "ಯಲಹಂಕ", "ವಿಜಯನಗರ", "ವೈಟ್‌ಫೀಲ್ಡ್" })]
    public async Task Same_named_localities_come_with_their_area(string lang, string[] expectedAreas)
    {
        // DEC-014: five places are called Vinayaka Layout; the area tells them apart, in the chosen language.
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var vinayakaLayoutIds = (await ItemsOfAsync(await client.GetAsync("/v1/localities?q=vinayaka%20layout")))
            .Where(item => item.GetProperty("name").GetString() == "Vinayaka Layout")
            .Select(item => item.GetProperty("id").GetString()).ToHashSet();

        var items = await ItemsOfAsync(await client.GetAsync($"/v1/localities?q=vinayaka%20layout&lang={lang}"));

        var areas = items.Where(item => vinayakaLayoutIds.Contains(item.GetProperty("id").GetString()))
            .Select(item => item.GetProperty("area").GetString()).Order(StringComparer.Ordinal);
        Assert.Equal(expectedAreas.Order(StringComparer.Ordinal), areas);
    }

    [Fact]
    public async Task A_suburb_has_no_area()
    {
        await using var factory = CreateFactory();

        var items = await ItemsOfAsync(await factory.CreateClient().GetAsync("/v1/localities?q=koramangala"));

        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("area").ValueKind);
    }

    [Theory]
    [InlineData("en", "Koramangala")]
    [InlineData("kn", "ಕೋರಮಂಗಲ")]
    public async Task Reverse_geocoding_names_the_nearest_locality_and_echoes_no_point(string lang, string name)
    {
        // API-20.8: { localityId, localityName }; "No raw point echoed beyond request".
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(ReversePath(Koramangala, lang));

        var body = await JsonOfAsync(response);
        Assert.Equal(["localityId", "localityName", "isInServiceRegion", "nearestServedArea"],
            body.EnumerateObject().Select(property => property.Name));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("nearestServedArea").ValueKind);
        Assert.Equal(KoramangalaId, body.GetProperty("localityId").GetString());
        Assert.Equal(name, body.GetProperty("localityName").GetString());
        Assert.True(body.GetProperty("isInServiceRegion").GetBoolean());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Reverse_geocoding_outside_bengaluru_says_so_and_names_no_locality()
    {
        // LOC-01.6: search stays allowed; the client shows "itsNearby currently covers Bengaluru".
        await using var factory = CreateFactory();

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync(ReversePath(Mysuru, "en")));

        Assert.Equal(JsonValueKind.Null, body.GetProperty("localityId").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("localityName").ValueKind);
        Assert.False(body.GetProperty("isInServiceRegion").GetBoolean());
        // Farther than the widest search reaches (50 km): no area is near enough to name.
        Assert.Equal(JsonValueKind.Null, body.GetProperty("nearestServedArea").ValueKind);
    }

    [Theory]
    [InlineData("en", "Sarjapura")]
    [InlineData("kn", "ಸರ್ಜಾಪುರ")]
    public async Task Reverse_geocoding_just_outside_bengaluru_names_the_nearest_town_that_is_served(string lang,
        string name)
    {
        // LOC-01.6, ST-119 slice 5: from Hosur the nearest place of any kind is a hamlet, which nobody would know.
        await using var factory = CreateFactory();

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync(ReversePath(Hosur, lang)));

        Assert.False(body.GetProperty("isInServiceRegion").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("localityId").ValueKind);
        var served = body.GetProperty("nearestServedArea");
        Assert.Equal(["locality", "distanceKm"], served.EnumerateObject().Select(property => property.Name));
        Assert.Equal(14, served.GetProperty("distanceKm").GetInt32());
        var locality = served.GetProperty("locality");
        Assert.Equal(name, locality.GetProperty("name").GetString());
        Assert.True(locality.GetProperty("centroid").GetProperty("lat").GetDouble() > Hosur.Lat);
        Assert.Equal(JsonValueKind.Null, locality.GetProperty("area").ValueKind);
    }

    [Fact]
    public async Task A_town_outside_the_region_is_not_named_as_served_even_when_it_is_nearer()
    {
        // The gazetteer may hold a place beyond the boundary. The test's town is deleted afterwards.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        try
        {
            await connection.ExecuteAsync("""
                INSERT INTO taxonomy.localities (id, name_en, kind, centroid)
                VALUES (@id::uuid, 'Town over the border', 'TOWN',
                        ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography)
                """, new { id = PolygonTestId, lat = Hosur.Lat, lon = Hosur.Lon });
            await using var factory = CreateFactory();

            var body = await JsonOfAsync(await factory.CreateClient().GetAsync(ReversePath(Hosur, "en")));

            Assert.Equal("Sarjapura", body.GetProperty("nearestServedArea").GetProperty("locality")
                .GetProperty("name").GetString());
        }
        finally
        {
            await connection.ExecuteAsync("DELETE FROM taxonomy.localities WHERE id = @id::uuid",
                new { id = PolygonTestId });
        }
    }

    [Fact]
    public async Task A_locality_whose_polygon_covers_the_point_wins_over_a_nearer_centroid()
    {
        // ADR-13: point-in-polygon first. A test locality far away gets a polygon around Koramangala's point; it is
        // deleted afterwards, so no seeded row changes.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        try
        {
            await connection.ExecuteAsync("""
                INSERT INTO taxonomy.localities (id, name_en, centroid, boundary)
                VALUES (@id::uuid, 'Polygon test', ST_GeogFromText('POINT(77.75 12.97)'), ST_GeogFromText(
                  'MULTIPOLYGON(((77.62 12.93, 77.63 12.93, 77.63 12.94, 77.62 12.94, 77.62 12.93)))'))
                """, new { id = PolygonTestId });
            await using var factory = CreateFactory();

            var body = await JsonOfAsync(await factory.CreateClient().GetAsync(ReversePath(Koramangala, "en")));

            Assert.Equal(PolygonTestId, body.GetProperty("localityId").GetString());
        }
        finally
        {
            await connection.ExecuteAsync("DELETE FROM taxonomy.localities WHERE id = @id::uuid",
                new { id = PolygonTestId });
        }
    }

    [Theory]
    [InlineData("lat=91&lon=77.6")]
    [InlineData("lat=12.9&lon=-181")]
    [InlineData("lat=12.9")]
    [InlineData("lat=NaN&lon=77.6")]
    [InlineData("lat=north&lon=77.6")]
    public async Task Reverse_geocoding_refuses_a_point_off_the_globe(string query)
    {
        await using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync($"/v1/geocode/reverse?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await CodeOfAsync(response));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::ffff:10.0.0.7")]   // how a dual-stack server sees an IPv4 client
    public async Task The_approximate_area_is_the_suburb_nearest_the_ip_location(string clientIp)
    {
        // LOC-01.7 with the fake geolocator (03 §1.7): local and private addresses are the Bengaluru centre, whose
        // nearest suburb is Richmond Town.
        await using var factory = CreateFactory(new TestHostOverrides(ClientIpAddress: IPAddress.Parse(clientIp)));

        var response = await factory.CreateClient().GetAsync("/v1/geocode/approximate-area");

        var body = await JsonOfAsync(response);
        Assert.Equal("Richmond Town", body.GetProperty("locality").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("attribution").ValueKind);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task The_approximate_area_carries_the_ip_databases_attribution_and_language()
    {
        var geolocator = new StubGeolocator(new IpLocation("IN", "Bengaluru", Koramangala, 25, DbIpAttribution));
        await using var factory = CreateFactory(new TestHostOverrides(ClientIpAddress: IPAddress.Parse("203.0.113.7"),
            IpGeolocator: geolocator));

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync("/v1/geocode/approximate-area?lang=kn"));

        var locality = body.GetProperty("locality");
        Assert.Equal(KoramangalaId, locality.GetProperty("id").GetString());
        Assert.Equal("ಕೋರಮಂಗಲ", locality.GetProperty("name").GetString());
        Assert.Equal(12.9352, locality.GetProperty("centroid").GetProperty("lat").GetDouble());
        Assert.Equal(DbIpAttribution, body.GetProperty("attribution").GetString());
        Assert.Equal(IPAddress.Parse("203.0.113.7"), geolocator.LookedUp);
    }

    public static TheoryData<string?, IpLocation?> UnknownAreas => new()
    {
        { "8.8.8.8", null },  // the fake knows no public address
        { null, null },       // no client address
        { "203.0.113.7", new IpLocation("IN", null, null, 25, DbIpAttribution) },      // the country only
        { "203.0.113.7", new IpLocation("IN", "Mysuru", Mysuru, 25, DbIpAttribution) }  // outside Bengaluru
    };

    [Theory]
    [MemberData(nameof(UnknownAreas))]
    public async Task There_is_no_approximate_area_when_the_ip_location_is_unknown_or_outside_bengaluru(
        string? clientIp, IpLocation? location)
    {
        // LOC-01.7: "Otherwise it falls back to LOC-01.3", the Bengaluru centre, which the client knows.
        await using var factory = CreateFactory(new TestHostOverrides(
            ClientIpAddress: clientIp is null ? null : IPAddress.Parse(clientIp),
            IpGeolocator: location is null ? null : new StubGeolocator(location)));

        var body = await JsonOfAsync(await factory.CreateClient().GetAsync("/v1/geocode/approximate-area"));

        Assert.Equal(JsonValueKind.Null, body.GetProperty("locality").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("attribution").ValueKind);
    }

    private DatabaseApiFactory CreateFactory(TestHostOverrides? overrides = null) =>
        new(database.ConnectionString, overrides: overrides);

    private static string ReversePath(GeoPoint point, string lang) =>
        FormattableString.Invariant($"/v1/geocode/reverse?lat={point.Lat}&lon={point.Lon}&lang={lang}");

    /// <summary>Answers every address with one location and remembers the address it was asked about.</summary>
    private sealed class StubGeolocator(IpLocation location) : IIpGeolocator
    {
        public IPAddress? LookedUp { get; private set; }

        public Task<IpLocation?> LookupAsync(IPAddress ipAddress, CancellationToken ct)
        {
            LookedUp = ipAddress;
            return Task.FromResult<IpLocation?>(location);
        }
    }
}
