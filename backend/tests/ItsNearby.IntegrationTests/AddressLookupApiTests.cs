using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 2, API-40.6a (design §14; security review ST-051 S-7): who may look up an address, the body's
/// bounds, the shared daily limit, and the confidence the preview carries.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AddressLookupApiTests(PostgresFixture database) : BranchApiTestBase(database)
{
    private const string Lookup = "/v1/provider/geo/geocode-address";

    private static object Address(string? line1 = "12, 80 Feet Road", string? landmark = "Opposite the park",
        string? localityId = Koramangala, string? pincode = "560034") =>
        new { line1, landmark, localityId, pincode };

    private static async Task<JsonElement> LookedUpAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ProviderApiTestHost.JsonAsync(response);
    }

    [Fact]
    public async Task A_draft_creator_gets_the_geocoders_point_for_an_address_in_its_locality()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);
        Geocoder.Answer = AtTheShop;

        var found = await LookedUpAsync(await host.PostAsync(Lookup, creator, Address()));

        Assert.Equal(AtTheShop, PointOf(found.GetProperty("point")));
        Assert.Equal(0.9, found.GetProperty("confidence").GetDouble());
        Assert.Equal("GEOCODED_ADDRESS", found.GetProperty("source").GetString());
        Assert.Equal("12, 80 Feet Road, Opposite the park, Koramangala, 560034, Bengaluru",
            Assert.Single(Geocoder.Texts));
    }

    [Fact]
    public async Task A_point_outside_the_chosen_locality_comes_back_with_low_confidence()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);
        Geocoder.Answer = TwoKilometresNorth;

        var found = await LookedUpAsync(await host.PostAsync(Lookup, creator, Address(landmark: null)));

        Assert.Equal(TwoKilometresNorth, PointOf(found.GetProperty("point")));
        Assert.Equal(0.3, found.GetProperty("confidence").GetDouble());
        Assert.Equal("12, 80 Feet Road, Koramangala, 560034, Bengaluru", Assert.Single(Geocoder.Texts));
    }

    [Fact]
    public async Task With_nothing_found_the_localitys_centre_comes_back_with_no_confidence()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);
        Geocoder.Answer = null;

        var found = await LookedUpAsync(await host.PostAsync(Lookup, creator, Address()));

        Assert.Equal((12.9352, 77.6245), PointOf(found.GetProperty("point")));
        Assert.Equal(0, found.GetProperty("confidence").GetDouble());
    }

    [Theory]
    [InlineData("OWNER", false)]
    [InlineData("BRANCH_MANAGER", true)]
    public async Task An_owner_or_branch_manager_of_any_business_may_look_up(string role, bool onABranch)
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var holder = await host.SignInAsUserAsync();
        await GrantAsync(holder.UserId, role, businessId, onABranch ? Guid.CreateVersion7() : null);
        Geocoder.Answer = AtTheShop;

        await LookedUpAsync(await host.PostAsync(Lookup, holder.Token, Address()));
    }

    [Fact]
    public async Task A_revoked_owner_is_refused_and_no_longer_owns_the_creators_draft()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var former = await host.SignInAsUserAsync();
        await GrantAsync(former.UserId, "OWNER", businessId, null);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @userId",
                new { userId = former.UserId });

        await AssertProblemAsync(await host.PostAsync(Lookup, former.Token, Address()), HttpStatusCode.Forbidden,
            "forbidden");
        Assert.Equal(HttpStatusCode.OK, (await host.PostAsync(Lookup, creator, Address())).StatusCode);
    }

    [Fact]
    public async Task A_catalog_editor_sets_no_location_so_is_refused()
    {
        await using var host = Host();
        var businessId = await host.CreateDraftAsync(await host.SignInAsync());
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", businessId, Guid.CreateVersion7());

        await AssertProblemAsync(await host.PostAsync(Lookup, editor.Token, Address()), HttpStatusCode.Forbidden,
            "forbidden");
    }

    [Fact]
    public async Task A_stranger_is_refused_before_the_body_is_read_and_no_look_up_is_counted()
    {
        // Permission first (developer lesson from slice 1): a bad body gets the same 403 and reaches no geocoder.
        await using var host = Host();
        var stranger = await host.SignInAsUserAsync();

        var good = await host.PostAsync(Lookup, stranger.Token, Address());
        var bad = await host.PostAsync(Lookup, stranger.Token, Address(line1: null, pincode: "110001"));

        await AssertProblemAsync(good, HttpStatusCode.Forbidden, "forbidden");
        await AssertProblemAsync(bad, HttpStatusCode.Forbidden, "forbidden");
        Assert.Empty(Geocoder.Texts);
        Assert.Equal(0, await LookUpsCountedAsync(stranger.UserId));
    }

    [Theory]
    [InlineData("owned by someone else")]
    [InlineData("archived")]
    [InlineData("verified")]
    [InlineData("revoked")]
    [InlineData("published once")]
    public async Task A_creator_whose_only_draft_has_moved_on_is_refused(string whatHappened)
    {
        // Revoked and published once: security review ST-060 C-4, the creator rule's one condition (S-13).
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(creator);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
        {
            if (whatHappened == "archived")
                await connection.ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id::uuid",
                    new { id = businessId });
            if (whatHappened == "verified")
                await connection.ExecuteAsync(
                    "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id::uuid",
                    new { id = businessId });
            if (whatHappened == "revoked")
                await connection.ExecuteAsync(
                    "UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id::uuid",
                    new { id = businessId });
            if (whatHappened == "published once")
                await connection.ExecuteAsync(
                    "UPDATE provider.businesses SET publication_status = 'HIDDEN' WHERE id = @id::uuid",
                    new { id = businessId });
        }
        if (whatHappened == "owned by someone else")
            await GrantAsync((await host.SignInAsUserAsync()).UserId, "OWNER", businessId, null);

        await AssertProblemAsync(await host.PostAsync(Lookup, creator, Address()), HttpStatusCode.Forbidden,
            "forbidden");
    }

    [Fact]
    public async Task A_creator_may_look_up_while_any_one_draft_is_still_unowned()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);
        // The newer draft is the owned one, so checking only the newest draft would refuse the creator.
        var ownedDraftId = await host.CreateDraftAsync(creator, "Ravi Electricals");
        await GrantAsync((await host.SignInAsUserAsync()).UserId, "OWNER", ownedDraftId, null);

        var response = await host.PostAsync(Lookup, creator, Address());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public static TheoryData<string, object> BadBodies => new()
    {
        { "no first line", Address(line1: "  ") },
        { "a first line too long", Address(line1: new string('a', 121)) },
        { "a landmark too long", Address(landmark: new string('a', 121)) },
        { "a line break", Address(line1: "12, 80 Feet Road\nCall 98450 12345") },
        { "a landmark's line break", Address(landmark: "Opposite\nthe park") },
        { "a pincode outside Bengaluru", Address(pincode: "110001") },
        { "no pincode", Address(pincode: null) },
        { "no locality", Address(localityId: null) },
        { "a locality that doesn't exist", Address(localityId: Guid.NewGuid().ToString()) }
    };

    [Theory]
    [MemberData(nameof(BadBodies))]
    public async Task A_bad_body_is_refused_before_any_look_up(string problem, object body)
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);

        var response = await host.PostAsync(Lookup, creator, body);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        Assert.True(Geocoder.Texts.Count == 0, problem);
    }

    [Fact]
    public async Task A_geocoder_that_is_down_answers_503()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        await host.CreateDraftAsync(creator);
        Geocoder.IsDown = true;

        await AssertProblemAsync(await host.PostAsync(Lookup, creator, Address()),
            HttpStatusCode.ServiceUnavailable, "dependency_unavailable");
    }

    [Fact]
    public async Task A_look_up_says_how_many_are_left_counting_saves_and_none_past_the_limit()
    {
        // ST-053 §33.8 (Q1, M4): `lookupsLeft` after each call; a location save takes one too, a GPS one included
        // (it checks the point against the address), as the web's countdown assumes (architect review of c1).
        await using var host = Host(new Dictionary<string, string?>
        {
            ["ShopLocation:GeocodeRequestsPerUserPerDay"] = "4"
        });
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner.Token);
        Geocoder.Answer = AtTheShop;

        var first = await LookedUpAsync(await host.PostAsync(Lookup, owner.Token, Address()));
        await CreatedAsync(await host.PostAsync(Branches, owner.Token, Storefront(businessId, AddressOnly())));
        await CreatedAsync(await host.PostAsync(Branches, owner.Token,
            Storefront(businessId, Gps(AtTheShop), name: "Meera Tailoring Annex")));
        var last = await LookedUpAsync(await host.PostAsync(Lookup, owner.Token, Address()));
        var over = await host.PostAsync(Lookup, owner.Token, Address());

        Assert.Equal((3, 0), (first.GetProperty("lookupsLeft").GetInt32(), last.GetProperty("lookupsLeft").GetInt32()));
        await AssertProblemAsync(over, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    [Fact]
    public async Task Look_ups_and_address_saves_share_one_daily_limit()
    {
        // 01 §4.4: one count per user and day for both (2 a day here).
        await using var host = Host(new Dictionary<string, string?>
        {
            ["ShopLocation:GeocodeRequestsPerUserPerDay"] = "2"
        });
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner.Token);
        Geocoder.Answer = AtTheShop;

        await LookedUpAsync(await host.PostAsync(Lookup, owner.Token, Address()));
        await CreatedAsync(await host.PostAsync(Branches, owner.Token, Storefront(businessId, AddressOnly())));
        var third = await host.PostAsync(Lookup, owner.Token, Address());

        await AssertProblemAsync(third, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(2, Geocoder.Texts.Count);
        Assert.Equal(3, await LookUpsCountedAsync(owner.UserId));
    }

    private async Task<int> LookUpsCountedAsync(Guid userId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT coalesce(sum(requests), 0)::int FROM provider.geocode_request_counts WHERE user_id = @userId",
            new { userId });
    }
}
