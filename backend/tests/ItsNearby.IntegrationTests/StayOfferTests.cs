using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-114 (RENT-05, 08 §5 Q5, DEC-091; design Docs/design/ST-114-pg-listings.md): kinds of room in a PG and a service
/// apartment through the API, from the seeded categories (migration 0074) to a guest's page and a search card. A room
/// for women is only ever in a branch that shows its area, never its address.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StayOfferTests(PostgresFixture database) : OfferIndexingTestBase(database)
{
    private const double Lat = 12.9339, Lon = 77.6206;

    private async Task<Dictionary<string, object?>> RoomAsync(Guid branchId, string who = "WOMEN",
        string slug = "pg-hostels", string name = "Double sharing room") => new()
        {
            ["branchId"] = branchId,
            ["newItem"] = new Dictionary<string, object?>
            {
                ["categoryId"] = await CategoryAsync(slug), ["kind"] = "SERVICE", ["name"] = name
            },
            ["priceType"] = "FIXED",
            ["priceAmount"] = 8500,
            ["priceUnit"] = "month",
            ["priceUnitKn"] = "ತಿಂಗಳು",
            ["attributes"] = new Dictionary<string, object?>
            {
                ["stay_sharing"] = "DOUBLE", ["stay_for"] = who, ["stay_food"] = true, ["stay_wifi"] = true,
                ["stay_ac"] = false, ["rental_min"] = 1, ["rental_min_period"] = "MONTH", ["rental_id_proof"] = true,
                ["rental_deposit"] = "One month, returned when leaving"
            },
            ["publish"] = true
        };

    /// <summary>The branch as one that shows its address, with a point to be found at.</summary>
    private Task ShowAddressAsync(Guid branchId) => ExecuteAsync("""
        UPDATE provider.branches SET location_type = 'STOREFRONT', public_address_text = '12 Sesame Lane',
          public_point = ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography
        WHERE id = @branchId
        """, new { branchId, Lat, Lon });

    private static async Task<JsonElement> GuestAsync(ProviderApiTestHost host, string path)
    {
        var response = await host.Auth.Client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    [Theory]
    [InlineData("pg-hostels", true)]
    [InlineData("service-apartments-guest-houses", false)]
    public async Task A_stay_takes_rooms_with_its_own_questions(string slug, bool isPg)
    {
        await using var host = Host();

        var category = await GuestAsync(host, $"/v1/categories/{await CategoryAsync(slug)}");

        var attributes = category.GetProperty("attributes").EnumerateArray()
            .ToDictionary(item => item.GetProperty("key").GetString()!);
        Assert.Equal((isPg, isPg), (attributes.ContainsKey("stay_for"), attributes.ContainsKey("stay_sharing")));
        Assert.True(attributes.ContainsKey("stay_food"));
        Assert.False(attributes.ContainsKey("rental_driving_licence"));
        Assert.Equal(["DAY", "WEEK", "MONTH"], attributes["rental_min_period"].GetProperty("enumOptions")
            .EnumerateArray().Select(option => option.GetProperty("value").GetString()));
        var profile = category.GetProperty("profile");
        Assert.False(profile.GetProperty("isRestricted").GetBoolean());
        Assert.Equal(["FIXED", "STARTING_AT"],
            profile.GetProperty("allowedPriceTypes").EnumerateArray().Select(type => type.GetString()));
    }

    [Theory]
    [InlineData("co living")]
    [InlineData("coliving")]
    [InlineData("PG, hostels & co-living")]
    public async Task Co_living_finds_the_same_category(string query)
    {
        await using var host = Host();

        var found = await GuestAsync(host, $"/v1/categories?q={Uri.EscapeDataString(query)}");

        Assert.Equal("pg-hostels", found.GetProperty("items")[0].GetProperty("slug").GetString());
    }

    [Fact]
    public async Task A_guest_reads_who_can_stay_and_what_is_included_and_no_address()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host); // area only, as every branch these tests make
        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token, await RoomAsync(branch.BranchId)));

        var page = await GuestAsync(host, $"/v1/offers/{offerId}");
        var list = await GuestAsync(host, $"/v1/branches/{branch.BranchId}/offers");

        foreach (var room in new[] { page, list.GetProperty("items")[0] })
        {
            var stay = room.GetProperty("stay");
            Assert.Equal("WOMEN", stay.GetProperty("for").GetString());
            Assert.Equal(["FOOD", "WIFI"], stay.GetProperty("included").EnumerateArray().Select(x => x.GetString()));
        }
        Assert.Equal("NOT_CONFIRMED", page.GetProperty("availability").GetProperty("state").GetString());
        Assert.Equal("SERVICE_AREA_ONLY", page.GetProperty("branch").GetProperty("locationType").GetString());
    }

    [Fact]
    public async Task A_room_for_women_is_refused_where_the_address_is_shown_and_no_other_is()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        await ShowAddressAsync(branch.BranchId);
        var refusal = new Dictionary<string, string> { ["attributes.stay_for"] = "needs_area_only" };

        var women = await CreateAsync(host, branch.Owner.Token, await RoomAsync(branch.BranchId));
        var draft = await RoomAsync(branch.BranchId);
        draft["publish"] = false;
        var asDraft = await CreateAsync(host, branch.Owner.Token, draft);
        var men = await CreatedOfferAsync(host, branch.Owner.Token, await RoomAsync(branch.BranchId, "MEN"));
        var changed = await PatchOfferAsync(host, branch.Owner.Token, men,
            new { attributes = new { stay_sharing = "DOUBLE", stay_for = "WOMEN" } });

        Assert.Equal(refusal, await FieldErrorsAsync(women));
        Assert.Equal(refusal, await FieldErrorsAsync(asDraft));
        Assert.Equal(refusal, await FieldErrorsAsync(changed));
        Assert.Equal("MEN", (await OfferAsync(host, branch.Owner.Token, OfferId(men))).GetProperty("attributes")
            .GetProperty("stay_for").GetString());
    }

    [Fact]
    public async Task A_copy_is_checked_against_the_branch_it_goes_to()
    {
        await using var host = Host();
        var (from, sibling) = await ManagedPairAsync(host);
        var room = await RoomAsync(from.BranchId);
        room["publish"] = false;
        var offerId = OfferId(await CreatedOfferAsync(host, from.Owner.Token, room));
        await ShowAddressAsync(sibling);

        var refused = await CopyOffersAsync(host, from.Owner.Token, CopyBody(from.BranchId, sibling, offerId));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("needs_area_only", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_room_has_no_rent_by_the_hour_and_says_its_sharing_and_who_can_stay()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var body = await RoomAsync(branch.BranchId);
        body["publish"] = false;
        body["priceUnit"] = "hour";
        body["attributes"] = new Dictionary<string, object?> { ["stay_food"] = true };

        var errors = await FieldErrorsAsync(await CreateAsync(host, branch.Creator.Token, body));

        Assert.Equal(new Dictionary<string, string>
        {
            ["priceUnit"] = "invalid", ["attributes.stay_for"] = "required", ["attributes.stay_sharing"] = "required"
        }, errors);
    }

    [Fact]
    public async Task A_service_apartment_isnt_asked_who_can_stay_and_may_show_its_address()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        await ShowAddressAsync(branch.BranchId);
        var body = await RoomAsync(branch.BranchId, slug: "service-apartments-guest-houses", name: "Studio");
        body["attributes"] = new Dictionary<string, object?> { ["stay_ac"] = true };
        body["priceUnit"] = "day";

        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token, body));

        var stay = (await GuestAsync(host, $"/v1/offers/{offerId}")).GetProperty("stay");
        Assert.False(stay.TryGetProperty("for", out _));
        Assert.Equal(["AC"], stay.GetProperty("included").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task A_search_card_says_who_can_stay_and_never_how_far_a_womens_PG_is()
    {
        await using var host = Host();
        var branch = await PublicBranchAsync(host, Home(Lat, Lon));
        var read = await ReadAsync(host, branch.Owner.Token, branch.BranchId);
        (await PutAsync(host, branch.Owner.Token, read, "service-areas",
            new { areas = new[] { new { kind = "RADIUS", radiusKm = 4 } } })).EnsureSuccessStatusCode();
        var offerId = OfferId(await CreatedOfferAsync(host, branch.Owner.Token,
            await RoomAsync(branch.BranchId, name: "Zephyrstay double sharing")));
        await DeliverOfferEventAsync(offerId);
        // Searched by its sharing and who can stay; "true" would match every room.
        var text = (await DocumentAsync(offerId)).TsvText;
        Assert.Contains("'women'", text, StringComparison.Ordinal);
        Assert.Contains("'double'", text, StringComparison.Ordinal);
        Assert.DoesNotContain("'true'", text, StringComparison.Ordinal);
        // Its area is where people who search find it: here, the very place it keeps private.
        var home = read.GetProperty("privateAddress");

        var found = await GuestAsync(host, "/v1/search?q=zephyrstay"
            + $"&lat={home.GetProperty("lat").GetDouble()}&lon={home.GetProperty("lon").GetDouble()}");

        var card = Assert.Single(found.GetProperty("results").EnumerateArray());
        Assert.True(card.GetProperty("isStay").GetBoolean());
        var stay = card.GetProperty("rental").GetProperty("stay");
        Assert.Equal("WOMEN", stay.GetProperty("for").GetString());
        Assert.Equal(["FOOD", "WIFI"], stay.GetProperty("included").EnumerateArray().Select(x => x.GetString()));
        Assert.False(card.TryGetProperty("distanceKm", out _));
        Assert.True(card.GetProperty("coversYourArea").GetBoolean());
        Assert.DoesNotContain(home.GetProperty("line1").GetString()!, found.GetRawText(), StringComparison.Ordinal);
    }
}
