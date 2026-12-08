using System.Globalization;
using System.Net;
using System.Text.Json;
using ItsNearby.SharedKernel;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-032 <c>GET /v1/search</c> (API-20.1) end to end over documents written by the indexer: the 05 §7 acceptance
/// criteria SRCH-01.1, SRCH-02.1, SRCH-03.1, SRCH-05.1, LOC-03.1 and LOC-05.1, pages and their caps, and refusals.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchApiTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Fact]
    public async Task Exact_offers_come_before_potential_sellers_which_carry_no_offer_details()
    {
        // SRCH-01.1, SRCH-05.1: the nearer shop that only "may sell" fans ranks after the farther exact offer.
        var offer = OfferAt(4) with
        {
            Brand = "Havells",
            Model = "Stealth Air",
            PriceType = "FIXED",
            PriceAmount = 2400,
            PriceConfirmedAt = DateTimeOffset.UtcNow.AddDays(-1),
            StockStatus = "IN_STOCK",
            StockConfirmedAt = DateTimeOffset.UtcNow.AddHours(-2)
        };
        var mayStock = BranchAt(0.5, "Sri Lakshmi Electricals", Fans);
        await SeedAsync([offer], [mayStock]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan"));

        Assert.Equal(["EXACT_OFFER", "POTENTIAL_SELLER"], KindsOf(response));
        var (exact, potential) = (ResultsOf(response)[0], ResultsOf(response)[1]);
        Assert.Equal(("Havells ceiling fan", 2400m, "FRESH"), (exact.GetProperty("title").GetString(),
            exact.GetProperty("price").GetProperty("amount").GetDecimal(),
            exact.GetProperty("stock").GetProperty("freshness").GetString()));
        Assert.True(exact.GetProperty("availabilityConfirmed").GetBoolean());
        Assert.Equal(4.0, exact.GetProperty("distanceKm").GetDouble(), 1);
        Assert.Equal(mayStock.BranchId, potential.GetProperty("branchId").GetGuid());
        Assert.All(new[] { "price", "stock", "model", "brand", "offerId", "title" },
            field => Assert.False(potential.TryGetProperty(field, out _), field));
        Assert.False(potential.GetProperty("availabilityConfirmed").GetBoolean());
        Assert.Equal("Product availability not confirmed", potential.GetProperty("disclaimer").GetString());
    }

    [Theory]
    [InlineData("ನಲ್ಲಿ ರಿಪೇರಿ", "kn")]
    [InlineData("nalli repair", "kn-Latn")]
    [InlineData("plumber", "en")]
    public async Task Tap_repair_in_kannada_or_its_latin_spelling_finds_plumbers(string query, string locale)
    {
        // SRCH-02.1: a plumbing provider whose own text never says "nalli".
        var plumber = BranchAt(2, "Sri Ganesh Services", Plumbing);
        await SeedAsync([], [plumber]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near(query));

        Assert.Equal([plumber.BranchId], IdsOf(response));
        Assert.Equal("PROVIDER", KindsOf(response)[0]);
        var summary = response.GetProperty("query");
        Assert.Equal(Guid.Parse(Plumbing), summary.GetProperty("interpretedCategory").GetProperty("id").GetGuid());
        Assert.Equal(("SERVICE", locale), (summary.GetProperty("intent").GetString(),
            summary.GetProperty("detectedLocale").GetString()));
    }

    [Fact]
    public async Task A_place_in_the_query_overrides_the_device_location()
    {
        // SRCH-03.1: "plumber in Whitefield" from Koramangala searches around Whitefield and says so.
        var whitefield = await WhitefieldCentreAsync();
        var nearWhitefield = BranchAt(0, "Whitefield Plumbing Works", Plumbing) with
        {
            PublicPoint = East(0.5, whitefield)
        };
        var nearDevice = BranchAt(0.5, "Koramangala Plumbers", Plumbing);
        await SeedAsync([], [nearWhitefield, nearDevice]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("plumber in whitefield"));

        Assert.Equal(nearWhitefield.BranchId, IdsOf(response)[0]);
        var location = response.GetProperty("location");
        Assert.Equal("QUERY_TEXT", location.GetProperty("originSource").GetString());
        Assert.Equal(Math.Round(whitefield.Lat, 3), location.GetProperty("origin").GetProperty("lat").GetDouble());
        var place = response.GetProperty("query").GetProperty("interpretedLocation");
        Assert.Equal((Guid.Parse(WhitefieldId), "Whitefield"), (place.GetProperty("localityId").GetGuid(),
            place.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task A_query_of_only_a_place_finds_everything_around_it_ring_by_ring()
    {
        // SRCH-03.1, LOC-03.1: "whitefield" alone has nothing to match, so every document around Whitefield matches
        // (07 SR-2, the probe that counts each ring from the location index). 5 and 10 km hold 1 offer, 20 km holds
        // 4 (3 needed); the one at 30 km is left out.
        var whitefield = await WhitefieldCentreAsync();
        var offers = new[] { 3, 12, 13, 14, 30 }
            .Select(kilometres => OfferAt(0) with { PublicPoint = East(kilometres, whitefield) }).ToList();
        await SeedAsync(offers);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("whitefield"));

        var location = response.GetProperty("location");
        Assert.Equal(("QUERY_TEXT", 20, 5), (location.GetProperty("originSource").GetString(),
            location.GetProperty("radiusKm").GetInt32(), location.GetProperty("radiusExpandedFromKm").GetInt32()));
        Assert.Equal(offers.Take(4).Select(offer => offer.Id), IdsOf(response));
    }

    [Fact]
    public async Task The_radius_grows_until_a_ring_has_enough_exact_offers()
    {
        // LOC-03.1: 1 exact offer within 5 km is not enough; 10 km has 4 (3 needed); the one at 15 km is left out.
        await SeedAsync([OfferAt(3), OfferAt(7), OfferAt(8), OfferAt(9), OfferAt(15)]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan"));

        var location = response.GetProperty("location");
        Assert.Equal((10, 5, true, "AUTO"), (location.GetProperty("radiusKm").GetInt32(),
            location.GetProperty("radiusExpandedFromKm").GetInt32(), location.GetProperty("autoExpanded").GetBoolean(),
            location.GetProperty("radiusMode").GetString()));
        Assert.Equal(4, ResultsOf(response).Count);
        Assert.Equal(["RADIUS_EXPANDED"], StringsOf(response.GetProperty("notices")));
        Assert.Equal(ResultsOf(response).Select(card => card.GetProperty("distanceKm").GetDouble()).Order(),
            ResultsOf(response).Select(card => card.GetProperty("distanceKm").GetDouble()));
    }

    [Fact]
    public async Task A_sparse_area_searches_the_widest_ring_and_a_chosen_radius_is_never_expanded()
    {
        await SeedAsync([OfferAt(3), OfferAt(30)]);
        await using var api = Api();
        var client = api.CreateClient();

        var automatic = await SearchAsync(client, Near("ceiling fan"));
        var manual = await SearchAsync(client, Near("ceiling fan", "&radiusKm=5"));
        var noExpansion = await SearchAsync(client, Near("ceiling fan", "&autoExpand=false"));

        Assert.Equal((50, 2), (automatic.GetProperty("location").GetProperty("radiusKm").GetInt32(),
            ResultsOf(automatic).Count));
        Assert.Equal((5, "MANUAL", 1), (manual.GetProperty("location").GetProperty("radiusKm").GetInt32(),
            manual.GetProperty("location").GetProperty("radiusMode").GetString(), ResultsOf(manual).Count));
        Assert.False(manual.GetProperty("location").GetProperty("autoExpanded").GetBoolean());
        Assert.Equal((5, 1), (noExpansion.GetProperty("location").GetProperty("radiusKm").GetInt32(),
            ResultsOf(noExpansion).Count));
    }

    [Theory]
    [InlineData("q=plumber")]
    [InlineData("categoryId=" + Plumbing)]
    [InlineData("q=whitefield")]
    public async Task Providers_whose_area_covers_you_count_in_the_first_ring_whatever_their_distance(string search)
    {
        // 07 SR-2/SD-3, LOC-05: for the radius ladder a service area covering the origin is 0 km away, and so is a
        // hybrid shop's whose storefront is 30 km away. With 2 needed the first ring is enough, with either probe: a
        // query or a category browse (match once, count every ring), or a query of only a place (count each ring from
        // the location index). The searcher stands at Whitefield's centre, so the place names where they are.
        var whitefield = await WhitefieldCentreAsync();
        var serviceAreaPro = BranchAt(0, "Neighbourhood Plumbing", Plumbing) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(whitefield, 4)
        };
        var hybridShop = BranchAt(0, "Hosur Road Plumbing Works", Plumbing) with
        {
            LocationType = "HYBRID",
            PublicPoint = East(30, whitefield),
            CoverageGeoJson = SquareAround(whitefield, 8)
        };
        await SeedAsync([], [serviceAreaPro, hybridShop]);
        await using var api = Api(("Search:Expansion:MinCount", "2"));

        var response = await SearchAsync(api.CreateClient(), string.Create(CultureInfo.InvariantCulture,
            $"/v1/search?{search}&lat={whitefield.Lat}&lon={whitefield.Lon}"));

        var location = response.GetProperty("location");
        Assert.Equal((5, false), (location.GetProperty("radiusKm").GetInt32(),
            location.GetProperty("autoExpanded").GetBoolean()));
        Assert.Equal(new[] { serviceAreaPro.BranchId, hybridShop.BranchId }.Order(), IdsOf(response).Order());
    }

    [Fact]
    public async Task Service_area_providers_show_that_they_cover_the_area_never_a_distance_and_local_ones_first()
    {
        // LOC-05.1, 07 SQ-9: no point, no distance, no coverage in the response; the 4 km² pro before the city-wide.
        var cityWide = BranchAt(0, "Bengaluru Plumbing Co", Plumbing) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(Origin, 30)
        };
        var local = cityWide with
        {
            Id = Guid.CreateVersion7(),
            Title = "Koramangala Plumbing",
            CoverageGeoJson = SquareAround(Origin, 2)
        };
        local = local with { BranchId = local.Id };
        await SeedAsync([], [cityWide, local]);
        await using var api = Api();

        var response = await api.CreateClient().GetAsync(Near("plumber"));
        var body = await response.Content.ReadAsStringAsync();

        var json = await JsonOfAsync(response);
        Assert.Equal([local.BranchId, cityWide.BranchId], IdsOf(json));
        Assert.All(ResultsOf(json), card =>
        {
            Assert.False(card.TryGetProperty("distanceKm", out _));
            Assert.True(card.GetProperty("coversYourArea").GetBoolean());
            Assert.Equal("SERVICE_AREA_ONLY", card.GetProperty("locationType").GetString());
        });
        Assert.DoesNotContain("coverage\"", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Polygon", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_category_browse_lists_what_is_filed_under_the_category()
    {
        var fanShop = BranchAt(1, "Sri Lakshmi Electricals", Fans);
        var fan = OfferAt(2);
        var plumber = BranchAt(1, "Sri Ganesh Services", Plumbing);
        await SeedAsync([fan], [fanShop, plumber]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), string.Create(CultureInfo.InvariantCulture,
            $"/v1/search?categoryId={Fans}&localityId={KoramangalaId}"));

        Assert.Equal([fan.Id, fanShop.BranchId], IdsOf(response));
        Assert.Equal("CATEGORY_BROWSE", response.GetProperty("query").GetProperty("intent").GetString());
        Assert.Equal("MANUAL", response.GetProperty("location").GetProperty("originSource").GetString());
    }

    [Fact]
    public async Task Pages_return_every_result_once_and_a_search_state_replays_its_page()
    {
        // API-01.4, 07 SR-5, SRCH-06.1.
        var offers = Enumerable.Range(1, 25).Select(index => OfferAt(index * 0.1)).ToList();
        await SeedAsync(offers);
        await using var api = Api();
        var client = api.CreateClient();

        var first = await SearchAsync(client, Near("ceiling fan"));
        var nextCursor = first.GetProperty("nextCursor").GetString()!;
        var second = await SearchAsync(client, Near("ceiling fan", $"&cursor={Uri.EscapeDataString(nextCursor)}"));
        var stateId = second.GetProperty("searchStateId").GetString()!;
        var replayed = await SearchAsync(client, $"/v1/search?searchStateId={Uri.EscapeDataString(stateId)}");

        Assert.Equal((20, 5), (ResultsOf(first).Count, ResultsOf(second).Count));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
        Assert.Equal(offers.Select(offer => offer.Id).Order(), IdsOf(first).Concat(IdsOf(second)).Order());
        Assert.Equal(IdsOf(second), IdsOf(replayed));
    }

    [Fact]
    public async Task A_guest_is_asked_to_sign_in_past_the_guest_cap()
    {
        // SRCH-X4: guests see at most 200 results (3 here), then 401 sign_in_required.
        await SeedAsync(Enumerable.Range(1, 6).Select(index => OfferAt(index * 0.1)).ToList());
        await using var api = Api(("Search:Paging:DefaultLimit", "2"), ("Search:Paging:GuestMaxResults", "3"));
        var client = api.CreateClient();

        var first = await SearchAsync(client, Near("ceiling fan"));
        var second = await SearchAsync(client, Near("ceiling fan",
            $"&cursor={Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!)}"));
        var third = await client.GetAsync(Near("ceiling fan",
            $"&cursor={Uri.EscapeDataString(second.GetProperty("nextCursor").GetString()!)}"));

        Assert.Equal((2, 1), (ResultsOf(first).Count, ResultsOf(second).Count));
        Assert.Equal(HttpStatusCode.Unauthorized, third.StatusCode);
        Assert.Equal(ErrorCodes.SignInRequired, await CodeOfAsync(third));
    }

    [Fact]
    public async Task A_signed_in_user_pages_past_the_guest_cap_up_to_the_signed_in_cap()
    {
        // SRCH-X4: signing in mid-way keeps the cursor; signed-in users stop at 1,000 (4 here) with no next cursor.
        await SeedAsync(Enumerable.Range(1, 6).Select(index => OfferAt(index * 0.1)).ToList());
        await using var host = new AuthTestHost(Database, settings: new Dictionary<string, string?>
        {
            ["Search:ProbeTimeoutMs"] = "10000",
            ["Search:Paging:DefaultLimit"] = "2",
            ["Search:Paging:GuestMaxResults"] = "3",
            ["Search:Paging:SignedInMaxResults"] = "4"
        });
        var first = await SearchAsync(host.Client, Near("ceiling fan", "&limit=3"));
        var accessToken = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        var next = await host.SendSignedInAsync(HttpMethod.Get, Near("ceiling fan",
            $"&limit=3&cursor={Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!)}"), accessToken);

        var lastPage = await JsonOfAsync(next);
        Assert.Single(ResultsOf(lastPage));
        Assert.Equal(JsonValueKind.Null, lastPage.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Expired_and_unpublished_documents_are_never_found()
    {
        // 03 §3.13: valid_until is checked again at query time, in case the index lags.
        var lapsed = OfferAt(1) with { ValidUntil = DateTimeOffset.UtcNow.AddHours(1) };
        var unpublished = OfferAt(1) with { IsPublished = false };
        var current = OfferAt(2);
        await SeedAsync([lapsed, unpublished, current]);
        await ExecuteAsync(
            "UPDATE search.search_documents SET valid_until = now() - interval '1 minute' WHERE id = @id",
            new { id = lapsed.Id });
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("ceiling fan"));

        Assert.Equal([current.Id], IdsOf(response));
    }

    [Fact]
    public async Task A_misspelt_title_is_still_found_by_its_similarity()
    {
        // 07 SR-3: the trigram index catches what the text index misses.
        var offer = OfferAt(1, title: "Orient Aeroquiet table fan");
        await SeedAsync([offer]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near("aeroquite"));

        Assert.Equal([offer.Id], IdsOf(response));
    }

    [Theory]
    [InlineData("ac repair", "Daikin AC repair service")]
    [InlineData("orient aeroquite", "Orient Aeroquiet table fan")]
    public async Task A_similar_title_resembles_every_keyword(string search, string title)
    {
        // 07 SD-5: a typo match, like a text match, needs every keyword. "ac repair" resembles any "... repair"
        // title as a whole (word similarity 0.7), so a laptop repair shop would count as relevant and stop the ladder.
        var wanted = OfferAt(1, title: title);
        var laptopRepair = OfferAt(2, title: "Dell laptop repair service");
        await SeedAsync([wanted, laptopRepair]);
        await using var api = Api();

        var response = await SearchAsync(api.CreateClient(), Near(search));

        Assert.Equal([wanted.Id], IdsOf(response));
    }

    [Fact]
    public async Task Search_answers_are_never_cached_and_outside_bengaluru_still_answer()
    {
        // LOC-01.6: Mysuru is outside the launch area; the search runs and says so.
        await SeedAsync([]);
        await using var api = Api();

        var response = await api.CreateClient().GetAsync("/v1/search?q=fan&lat=12.2958&lon=76.6394");
        var refused = await api.CreateClient().GetAsync("/v1/search?q=fan");

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("no-store", refused.Headers.CacheControl?.ToString());
        // Nothing within 5 km, so the ladder also went to 50 km.
        Assert.Equal(["RADIUS_EXPANDED", "OUTSIDE_COVERAGE"],
            StringsOf((await JsonOfAsync(response)).GetProperty("notices")));
        Assert.Equal("DISABLED", (await JsonOfAsync(await api.CreateClient().GetAsync(
            "/v1/search?q=fan&lat=12.2958&lon=76.6394"))).GetProperty("meta").GetProperty("thirdPartyStatus")
            .GetString());
    }

    [Theory]
    [InlineData("/v1/search?lat=12.93&lon=77.62", "validation_failed", "q or categoryId is required.")]
    [InlineData("/v1/search?q=fan", "validation_failed", null)]
    [InlineData("/v1/search?q=fan&lat=12.93", "validation_failed", "lat and lon must be sent together.")]
    [InlineData("/v1/search?q=fan&lat=north&lon=77.62", "validation_failed", null)]
    [InlineData("/v1/search?q=fan&lat=12.93&lon=77.62&radiusKm=7", "validation_failed", null)]
    [InlineData("/v1/search?q=fan&lat=12.93&lon=77.62&openNow=true", "validation_failed", null)]
    [InlineData("/v1/search?q=fan&localityId=0193a000-0000-7000-8fff-0000000000ff", "validation_failed",
        "localityId is not a known locality.")]
    [InlineData("/v1/search?q=fan&lat=12.93&lon=77.62&cursor=forged", "invalid_cursor", null)]
    [InlineData("/v1/search?searchStateId=forged", "invalid_cursor", null)]
    public async Task Invalid_searches_are_400_problems(string url, string code, string? detail)
    {
        await using var api = Api();

        var response = await api.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ProblemOfAsync(response);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        if (detail is not null) Assert.Equal(detail, problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_query_longer_than_200_characters_is_refused()
    {
        await using var api = Api();

        var response = await api.CreateClient().GetAsync(Near(new string('a', 201)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("q must be at most 200 characters.",
            (await ProblemOfAsync(response)).GetProperty("detail").GetString());
    }

    /// <summary>Whitefield's centre in the migrated gazetteer.</summary>
    private async Task<GeoPoint> WhitefieldCentreAsync()
    {
        var centre = (await QueryAsync<(double Lat, double Lon)>(
            "SELECT ST_Y(centroid::geometry), ST_X(centroid::geometry) FROM taxonomy.localities WHERE id = @id::uuid",
            new { id = WhitefieldId })).Single();
        return new GeoPoint(centre.Lat, centre.Lon);
    }
}
