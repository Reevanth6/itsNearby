using System.Net;
using System.Text.Json;
using static ItsNearby.IntegrationTests.JsonScan;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a1: API-40.6b <c>GET /v1/provider/businesses/{id}/branches</c> (design §14, architect F11, security
/// review ST-053 S-1, S-2; DEC-054 items 7 and 9): who sees which branches, each field, and the 404 for everyone else.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchListApiTests(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    private const string BusinessNotFound = "No such business or claim.";

    [Fact]
    public async Task An_owner_lists_every_branch_but_archived_ones_by_name_with_the_fields_of_API_40_6b()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var storefrontId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Anand Tailoring");
        var archivedId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Archived Tailoring");
        await ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id", archivedId);
        var storefront = await ReadAsync(host, ready.Owner.Token, storefrontId);

        var items = await ListAsync(host, ready.Owner.Token, ready.BusinessId);

        Assert.Equal([storefrontId, ready.BranchId], items.Select(item => item.GetProperty("id").GetGuid()));
        Assert.All(items, item => Assert.Equal(
        [
            "hasHours", "id", "isLocationApproximate", "liveStatus", "liveStatusTag", "localityName", "locationReview",
            "locationType", "name", "nameKn",
            "publishBlockers", "status", "version"
        ], NamesOf(item)));
        var listed = items[0];
        Assert.Equal(
            ("Anand Tailoring", "DRAFT", "STOREFRONT", "Koramangala", storefront.GetProperty("version").GetInt32()),
            (listed.GetProperty("name").GetString(), listed.GetProperty("status").GetString(),
                listed.GetProperty("locationType").GetString(), listed.GetProperty("localityName").GetString(),
                listed.GetProperty("version").GetInt32()));
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("nameKn").ValueKind);
        Assert.False(listed.GetProperty("hasHours").GetBoolean());
        Assert.Equal(["public_phone_missing"], BlockersOf(listed));
        Assert.Empty(BlockersOf(items[1]));
    }

    [Fact]
    public async Task The_blockers_are_the_publish_checklists_own_codes()
    {
        // F11: the list reuses API-40.13's facts and rules, so what it shows is what publishing would refuse.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var storefrontId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'PENDING' WHERE id = @id",
            ready.BusinessId);
        var storefront = await ReadAsync(host, ready.Owner.Token, storefrontId);

        var listed = (await ListAsync(host, ready.Owner.Token, ready.BusinessId))
            .Single(item => item.GetProperty("id").GetGuid() == storefrontId);
        var refused = await PublishAsync(host, ready.Owner.Token, storefront);

        Assert.Equal(["business_not_verified", "public_phone_missing"], BlockersOf(listed));
        await AssertErrorsAsync(refused, [.. BlockersOf(listed)]);
    }

    [Fact]
    public async Task Hours_a_location_review_and_a_live_status_show_on_their_branch()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var storefrontId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        await AddHoursAsync(storefrontId, "OPENING", 1, "09:00", "18:00");
        await ExecuteAsync("""
            UPDATE provider.branches SET location_review_reason = 'GPS_UNCHECKED', location_review_since = now()
            WHERE id = @id
            """, storefrontId);
        await SetLiveStatusAsync(storefrontId, "BUSY", setMinutesAgo: 10, endsInMinutes: 50);
        await SetLiveStatusAsync(ready.BranchId, "AVAILABLE", setMinutesAgo: 180, endsInMinutes: -60);

        var items = await ListAsync(host, ready.Owner.Token, ready.BusinessId);
        var storefront = items.Single(item => item.GetProperty("id").GetGuid() == storefrontId);
        var expired = items.Single(item => item.GetProperty("id").GetGuid() == ready.BranchId);

        Assert.True(storefront.GetProperty("hasHours").GetBoolean());
        Assert.Equal(["reason"], NamesOf(storefront.GetProperty("locationReview")));
        Assert.Equal("GPS_UNCHECKED", storefront.GetProperty("locationReview").GetProperty("reason").GetString());
        Assert.Contains("location_under_review", BlockersOf(storefront));
        var liveStatus = storefront.GetProperty("liveStatus");
        Assert.Equal(["expiresAt", "isCurrent", "status"], NamesOf(liveStatus));
        Assert.Equal(("BUSY", true), (liveStatus.GetProperty("status").GetString(),
            liveStatus.GetProperty("isCurrent").GetBoolean()));
        // INV-06: an expired status is still listed, never current.
        Assert.Equal(("AVAILABLE", false), (expired.GetProperty("liveStatus").GetProperty("status").GetString(),
            expired.GetProperty("liveStatus").GetProperty("isCurrent").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, expired.GetProperty("locationReview").ValueKind);
    }

    [Theory]
    [InlineData("STOREFRONT", "GEOCODED_ADDRESS", true)]
    [InlineData("STOREFRONT", "OWNER_GPS", false)]
    [InlineData("SERVICE_AREA_ONLY", "GEOCODED_ADDRESS", false)]
    public async Task A_place_from_the_typed_address_shows_as_approximate(string locationType, string source,
        bool isApproximate)
    {
        // ADR-13 safeguard 3, ST-119 slice 5: its owner is asked to confirm it at the shop. A provider who comes to
        // the customer shows no place, so there is nothing to confirm (LOC-05).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var storefrontId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        // The table lets a provider who comes to the customer keep no public point and no public address (0032).
        var place = locationType == "SERVICE_AREA_ONLY" ? ", public_point = NULL, public_address_text = NULL" : "";
        await ExecuteAsync($"""
            UPDATE provider.branches SET location_source = '{source}', location_type = '{locationType}'{place}
            WHERE id = @id
            """, storefrontId);

        var listed = (await ListAsync(host, ready.Owner.Token, ready.BusinessId))
            .Single(item => item.GetProperty("id").GetGuid() == storefrontId);

        Assert.Equal(isApproximate, listed.GetProperty("isLocationApproximate").GetBoolean());
    }

    [Theory]
    [InlineData("UNMANAGED")]
    [InlineData("NEVER_MANAGED")]
    public async Task A_listing_nobody_manages_lists_no_live_status(string managementStatus)
    {
        // F11, D037: the profile's rule.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, managementStatus);
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 10, endsInMinutes: 50);

        var listed = Assert.Single(await ListAsync(host, ready.Owner.Token, ready.BusinessId));

        Assert.Equal(JsonValueKind.Null, listed.GetProperty("liveStatus").ValueKind);
    }

    [Fact]
    public async Task A_branch_manager_and_a_catalog_editor_list_only_the_branches_their_roles_name()
    {
        // S-1: a CATALOG_EDITOR sees its own branch, as a BRANCH_MANAGER does.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var siblingId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        var manager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        var both = await host.SignInAsUserAsync();
        var businessId = ready.BusinessId.ToString();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", businessId, ready.BranchId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", businessId, siblingId);
        await GrantAsync(both.UserId, "BRANCH_MANAGER", businessId, ready.BranchId);
        await GrantAsync(both.UserId, "CATALOG_EDITOR", businessId, siblingId);

        Assert.Equal([ready.BranchId], await ListedIdsAsync(host, manager.Token, ready.BusinessId));
        Assert.Equal([siblingId], await ListedIdsAsync(host, editor.Token, ready.BusinessId));
        Assert.Equal([siblingId, ready.BranchId], await ListedIdsAsync(host, both.Token, ready.BusinessId));
    }

    [Fact]
    public async Task A_drafts_creator_lists_its_branches_until_someone_owns_the_business()
    {
        // S-1, S-13: the creator rule of every other provider check.
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator.Token);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator.Token, ServiceArea(businessId, Home())));

        var asCreator = await ListedIdsAsync(host, creator.Token, Guid.Parse(businessId));
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", businessId, null);
        var afterClaim = await host.SendAsync(HttpMethod.Get, ListPath(Guid.Parse(businessId)), creator.Token);

        Assert.Equal([branch.GetProperty("id").GetGuid()], asCreator);
        await AssertNotFoundAsync(afterClaim, BusinessNotFound);
    }

    [Fact]
    public async Task Everyone_else_gets_the_same_404_and_a_guest_401()
    {
        // S-1, S-2, DEC-054 item 7, API-04.2: another business's owner, a customer with no role, an unknown id and an
        // archived business answer alike.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var other = await ReadyBranchAsync(host);
        var customer = await host.SignInAsync();
        var archived = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", archived.BusinessId);

        var answers = new[]
        {
            await host.SendAsync(HttpMethod.Get, ListPath(ready.BusinessId), other.Owner.Token),
            await host.SendAsync(HttpMethod.Get, ListPath(ready.BusinessId), customer),
            await host.SendAsync(HttpMethod.Get, ListPath(Guid.NewGuid()), ready.Owner.Token),
            await host.SendAsync(HttpMethod.Get, ListPath(archived.BusinessId), archived.Owner.Token)
        };
        var guest = await host.Auth.SendSignedInAsync(HttpMethod.Get, ListPath(ready.BusinessId), null);

        foreach (var answer in answers) await AssertNotFoundAsync(answer, BusinessNotFound);
        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
    }

    [Fact]
    public async Task A_service_area_providers_list_holds_no_address_point_or_private_value()
    {
        // LOC-05.3 scanner (ST-040 S-1, ST-053 S-2): a SERVICE_AREA_ONLY branch with a private address, a pincode and
        // a private GPS point, beside a storefront: no location key and no private value anywhere in the answer.
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator.Token);
        await CreatedAsync(await host.PostAsync(Branches, creator.Token,
            ServiceArea(businessId, Home(KoramangalaCentre.Lat, KoramangalaCentre.Lon))));
        await StorefrontOfAsync(host, creator.Token, Guid.Parse(businessId));

        var answer = await OkJsonAsync(host, creator.Token, ListPath(Guid.Parse(businessId)));

        Assert.Empty(KeysOf(answer).Intersect(BranchPreviewApiTests.LocationKeys));
        Assert.Empty(KeysOf(answer).Intersect(["privateAddress", "line1", "landmark", "point", "publicLocation"]));
        Assert.DoesNotContain(StringValuesOf(answer), value =>
            BranchPreviewApiTests.PrivateValues.Any(value.Contains) || value.Contains("80 Feet Road"));
    }

    [Fact]
    public async Task Kannada_names_the_locality_in_kannada()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var english = Assert.Single(await ListAsync(host, ready.Owner.Token, ready.BusinessId));
        var kannada = Assert.Single(await ListAsync(host, ready.Owner.Token, ready.BusinessId, "?lang=kn"));

        Assert.Equal("Koramangala", english.GetProperty("localityName").GetString());
        Assert.Equal("ಕೋರಮಂಗಲ", kannada.GetProperty("localityName").GetString());
    }

    private static List<string> BlockersOf(JsonElement item) =>
        item.GetProperty("publishBlockers").EnumerateArray().Select(code => code.GetString() ?? "").ToList();

    private static async Task<List<Guid>> ListedIdsAsync(ProviderApiTestHost host, string token, Guid businessId) =>
        (await ListAsync(host, token, businessId)).Select(item => item.GetProperty("id").GetGuid()).ToList();
}
