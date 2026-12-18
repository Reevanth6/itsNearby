using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 1: a shop's location (01 §4.4; design §5, §13; security review ST-051 S-1, S-2): GPS or the server's
/// geocode, checked against its address, its locality and Bengaluru.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchLocationApiTests(PostgresFixture database) : BranchApiTestBase(database)
{
    [Fact]
    public async Task A_shop_located_by_gps_at_its_address_is_a_confirmed_draft()
    {
        // API-40.6, 01 §4.4: the GPS point is the shop's; the address's geocode agrees within 300 m.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = (12.9352, 77.6245);

        var response = await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop)));
        var branch = await CreatedAsync(response);

        Assert.Equal("DRAFT", branch.GetProperty("status").GetString());
        Assert.Equal(AtTheShop, PointOf(branch.GetProperty("publicLocation")));
        Assert.Equal("12, 80 Feet Road", branch.GetProperty("publicLocation").GetProperty("addressText").GetString());
        Assert.Equal("OWNER_GPS", branch.GetProperty("locationSource").GetString());
        Assert.Equal(15, branch.GetProperty("locationAccuracyM").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, branch.GetProperty("locationConfirmedAt").ValueKind);
        Assert.False(branch.GetProperty("isLocationApproximate").GetBoolean());
        Assert.Null(ReviewReasonOf(branch));
        Assert.Equal(JsonValueKind.Null, branch.GetProperty("privateAddress").ValueKind);
        Assert.Equal($"\"{branch.GetProperty("version").GetInt32()}\"", response.Headers.ETag?.Tag);
        Assert.Equal($"{Branches}/{branch.GetProperty("id").GetString()}", response.Headers.Location?.OriginalString);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("12, 80 Feet Road, Koramangala, 560034, Bengaluru", Assert.Single(Geocoder.Texts));
    }

    [Fact]
    public async Task A_shop_located_by_its_address_takes_the_servers_geocode_and_is_approximate()
    {
        // Security review ST-051 S-2: the server finds the point; design §12: shown as "~{km} km".
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = (12.9340, 77.6230);

        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, AddressOnly())));

        Assert.Equal((12.9340, 77.6230), PointOf(branch.GetProperty("publicLocation")));
        Assert.Equal("GEOCODED_ADDRESS", branch.GetProperty("locationSource").GetString());
        Assert.Equal(JsonValueKind.Null, branch.GetProperty("locationAccuracyM").ValueKind);
        Assert.Equal(JsonValueKind.Null, branch.GetProperty("locationConfirmedAt").ValueKind);
        Assert.True(branch.GetProperty("isLocationApproximate").GetBoolean());
    }

    [Fact]
    public async Task An_address_the_geocoder_cant_find_is_placed_at_its_localitys_centre()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = null;

        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, AddressOnly())));

        Assert.Equal((12.9352, 77.6245), PointOf(branch.GetProperty("publicLocation")));
        Assert.True(branch.GetProperty("isLocationApproximate").GetBoolean());
    }

    [Fact]
    public async Task While_the_geocoder_is_down_an_address_only_save_waits_and_a_gps_save_is_checked_by_locality()
    {
        // Design §13: 503 for an address alone; a GPS point inside its locality passes, one outside is flagged.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.IsDown = true;

        var addressOnly = await host.PostAsync(Branches, owner, Storefront(businessId, AddressOnly()));
        var inLocality = await CreatedAsync(await host.PostAsync(Branches, owner,
            Storefront(businessId, Gps(AtTheShop))));
        var outsideLocality = await CreatedAsync(await host.PostAsync(Branches, owner,
            Storefront(businessId, Gps(TwoKilometresNorth), "Meera Tailoring 2")));

        await AssertProblemAsync(addressOnly, HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        Assert.Null(ReviewReasonOf(inLocality));
        Assert.Equal("GPS_UNCHECKED", ReviewReasonOf(outsideLocality));
        // A draft has nothing public to protect: the point is stored with its reason, nothing pending.
        Assert.Equal(TwoKilometresNorth, PointOf(outsideLocality.GetProperty("publicLocation")));
        Assert.Equal(JsonValueKind.Null,
            outsideLocality.GetProperty("locationReview").GetProperty("pending").ValueKind);
    }

    [Fact]
    public async Task A_gps_point_far_from_its_address_is_flagged_for_staff()
    {
        // Security review ST-051 S-2: GPS from elsewhere can't place a shop unchecked.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = (12.9352, 77.6245);

        var branch = await CreatedAsync(await host.PostAsync(Branches, owner,
            Storefront(businessId, Gps(TwoKilometresNorth))));

        Assert.Equal("GPS_FAR_FROM_ADDRESS", ReviewReasonOf(branch));
    }

    [Fact]
    public async Task Address_look_ups_stop_at_the_daily_limit_and_a_gps_save_still_works()
    {
        // 01 §4.4 (2 a day here), counted in the database; the user's earlier days are dropped as today's is counted.
        await using var host = Host(new Dictionary<string, string?>
        {
            ["ShopLocation:GeocodeRequestsPerUserPerDay"] = "2"
        });
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner.Token);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.geocode_request_counts (user_id, day, requests)
            VALUES (@userId, (now() AT TIME ZONE 'Asia/Kolkata')::date - 1, 20)
            """, new { userId = owner.UserId });
        Geocoder.Answer = AtTheShop;

        for (var save = 1; save <= 2; save++)
            await CreatedAsync(await host.PostAsync(Branches, owner.Token, Storefront(businessId, AddressOnly())));
        var third = await host.PostAsync(Branches, owner.Token, Storefront(businessId, AddressOnly()));
        var byGps = await CreatedAsync(await host.PostAsync(Branches, owner.Token,
            Storefront(businessId, Gps(TwoKilometresNorth))));

        await AssertProblemAsync(third, HttpStatusCode.TooManyRequests, "rate_limited");
        // Over the limit a GPS point is checked against its locality, as when the geocoder is down.
        Assert.Equal("GPS_UNCHECKED", ReviewReasonOf(byGps));
        Assert.Equal(2, Geocoder.Texts.Count);
        var counted = (await connection.QueryAsync<int>(
            "SELECT requests FROM provider.geocode_request_counts WHERE user_id = @userId",
            new { userId = owner.UserId })).ToList();
        Assert.Equal(4, Assert.Single(counted));
    }

    [Fact]
    public async Task A_location_outside_bengaluru_or_a_rough_gps_fix_is_refused()
    {
        // DB-02.3 and 01 §4.4.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = Mumbai;

        var outside = await host.PostAsync(Branches, owner, Storefront(businessId, Gps(Mumbai)));
        var geocodedOutside = await host.PostAsync(Branches, owner, Storefront(businessId, AddressOnly()));
        var rough = await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop, accuracyM: 101)));

        await AssertProblemAsync(outside, HttpStatusCode.UnprocessableEntity, "coverage_outside_service_region");
        await AssertProblemAsync(geocodedOutside, HttpStatusCode.UnprocessableEntity,
            "coverage_outside_service_region");
        await AssertProblemAsync(rough, HttpStatusCode.UnprocessableEntity, "location_accuracy_too_low");
    }

    [Fact]
    public async Task A_patch_whose_location_cant_be_found_or_lies_outside_bengaluru_changes_nothing()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));

        Geocoder.IsDown = true;
        var addressOnly = await PatchAsync(host, owner, branch, new { publicLocation = AddressOnly() });
        Geocoder.IsDown = false;
        var outside = await PatchAsync(host, owner, branch, new { publicLocation = Gps(Mumbai) });
        var unchanged = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());

        await AssertProblemAsync(addressOnly, HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
        await AssertProblemAsync(outside, HttpStatusCode.UnprocessableEntity, "coverage_outside_service_region");
        Assert.Equal(AtTheShop, PointOf(unchanged.GetProperty("publicLocation")));
        Assert.Equal(branch.GetProperty("version").GetInt32(), unchanged.GetProperty("version").GetInt32());
        Assert.Empty(await ChangesAsync(branch.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task A_shops_first_point_after_none_is_a_change_with_no_distance()
    {
        // A listing can reach its owner without a point (claimed, ST-050); its first point is still counted.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        var branchId = branch.GetProperty("id").GetGuid();
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE provider.branches SET public_point = NULL WHERE id = @branchId",
                new { branchId });

        var located = await PatchedAsync(host, owner, await ReadAsync(host, owner, branchId),
            new { publicLocation = Gps(AtTheShop) });

        Assert.Equal(AtTheShop, PointOf(located.GetProperty("publicLocation")));
        Assert.Equal(new LocationChange(null, null), Assert.Single(await ChangesAsync(branchId)));
    }

    [Fact]
    public async Task A_published_shop_moved_far_keeps_its_point_until_staff_check_the_new_one()
    {
        // Security review ST-051 S-1: a takeover can't move a live shop at once.
        await using var host = Host();
        var signedIn = await host.SignInAsUserAsync();
        var owner = signedIn.Token;
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = TwoKilometresNorth;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner,
            Storefront(businessId, Gps(TwoKilometresNorth))));
        var branchId = branch.GetProperty("id").GetGuid();
        // A draft's creator never edits a PUBLISHED branch (ST-060 A-19), so the creator owns it first.
        await GrantAsync(signedIn.UserId, "OWNER", businessId, null);
        await SetStatusAsync(branchId, "PUBLISHED");
        Geocoder.Answer = AtTheShop;

        try
        {
            var moved = await PatchedAsync(host, owner, await ReadAsync(host, owner, branchId),
                new { publicLocation = Gps(AtTheShop, addressText: "1, 100 Feet Road") });
            Geocoder.Answer = TwoKilometresNorth;
            var staysNear = await PatchedAsync(host, owner, moved, new
            {
                publicLocation = Gps((12.9536, 77.6249), addressText: "12, 80 Feet Road")
            });

            Assert.Equal("MOVED_FAR", ReviewReasonOf(moved));
            Assert.Equal(TwoKilometresNorth, PointOf(moved.GetProperty("publicLocation")));
            Assert.Equal("12, 80 Feet Road",
                moved.GetProperty("publicLocation").GetProperty("addressText").GetString());
            var pending = moved.GetProperty("locationReview").GetProperty("pending");
            Assert.Equal(AtTheShop, PointOf(pending));
            Assert.Equal("1, 100 Feet Road", pending.GetProperty("addressText").GetString());
            // A later move that needs no check replaces the public point and drops the pending one.
            Assert.Null(ReviewReasonOf(staysNear));
            Assert.Equal((12.9536, 77.6249), PointOf(staysNear.GetProperty("publicLocation")));

            var changes = (await ChangesAsync(branchId)).ToList();
            Assert.Equal(2, changes.Count);
            Assert.Contains(changes, change => change is { ReviewReason: "MOVED_FAR", MovedM: > 1900 });
        }
        finally
        {
            await SetStatusAsync(branchId, "DRAFT");
        }
    }

    [Fact]
    public async Task The_fourth_location_change_in_30_days_waits_for_staff()
    {
        // 01 §4.4: three changes a month; the first point isn't a change.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));

        for (var change = 1; change <= 3; change++)
        {
            branch = await PatchedAsync(host, owner, branch, new { publicLocation = Gps(AtTheShop, 10 + change) });
            Assert.Null(ReviewReasonOf(branch));
        }
        var fourth = await PatchedAsync(host, owner, branch, new { publicLocation = Gps(AtTheShop, 5) });

        Assert.Equal("CHANGE_LIMIT", ReviewReasonOf(fourth));
        Assert.Equal(4, (await ChangesAsync(fourth.GetProperty("id").GetGuid())).Count());
    }
}
