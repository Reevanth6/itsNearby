using System.Net;
using static ItsNearby.IntegrationTests.JsonScan;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a1: <c>GET /v1/provider/branches/{id}/public-preview</c> (design §14, architect F9, security review
/// ST-053 S-2, S-4, UX B1; LOC-05.2, LOC-05.3): the public profile's own builder over the branch, draft or published,
/// for those who may read the branch, and the same 404 for everyone else.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchPreviewApiTests(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    private const string BranchNotFound = "No such branch.";

    /// <summary>LOC-05.1's keys (ProfilePrivacyTests), and the private address's.</summary>
    internal static readonly string[] LocationKeys =
    [
        "lat", "lon", "addressText", "distance", "distanceKm", "pincode", "coverage", "centerGeneralized",
        "privateAddress", "line1", "line2", "landmark"
    ];

    /// <summary>The private address <see cref="BranchApiTestBase.Home"/> seeds: none may leave the server.</summary>
    internal static readonly string[] PrivateValues = ["4, 2nd Cross", "Koramangala 4th Block", "Near the temple",
        "560034"];

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(true, "?lang=kn")]
    public async Task A_published_branchs_preview_is_its_public_profile_exactly(bool isStorefront, string query)
    {
        // F9, S-4, B1: the same builder over the same columns; a signed-in reader's variant (public contacts).
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var ready = await PublishedBranchAsync(host,
            isStorefront ? businessId => Storefront(businessId, Gps(AtTheShop)) : null);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        // ST-121: the preview shows the website customers get, not the one that waits.
        await ExecuteAsync("""
            UPDATE provider.businesses SET website_url = 'https://new.example.in',
              approved_website_url = 'https://meera.example.in' WHERE id = @id
            """, ready.BusinessId);
        await AddHoursAsync(ready.BranchId, "OPENING", 1, "09:00", "18:00");
        await AddSpecialHoursAsync(ready.BranchId, TodayOf(host).AddDays(5), TodayOf(host).AddDays(5), "CLOSED",
            "Ugadi");
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 5, endsInMinutes: 55);

        var preview = await OkJsonAsync(host, ready.Owner.Token, PreviewPath(ready.BranchId) + query);
        var profile = await OkJsonAsync(host, ready.Owner.Token, $"/v1/branches/{ready.BranchId}{query}");

        Assert.Equal(profile.GetRawText(), preview.GetRawText());
        Assert.Equal(("AVAILABLE", "https://meera.example.in"), (preview.GetProperty("contactAccess").GetString(),
            preview.GetProperty("website").GetString()));
        Assert.Equal(isStorefront, preview.TryGetProperty("publicLocation", out _));
    }

    [Fact]
    public async Task A_drafts_preview_is_built_although_customers_cant_see_it()
    {
        // §14: a draft has a preview too; the public profile still answers 404 for it.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var preview = await OkJsonAsync(host, ready.Owner.Token, PreviewPath(ready.BranchId));
        var profile = await host.SendAsync(HttpMethod.Get, $"/v1/branches/{ready.BranchId}", ready.Owner.Token);

        Assert.Equal(HttpStatusCode.NotFound, profile.StatusCode);
        Assert.Equal((ready.BranchId, "Ravi Plumbing", "SERVICE_AREA_ONLY"), (preview.GetProperty("id").GetGuid(),
            preview.GetProperty("name").GetString(), preview.GetProperty("locationType").GetString()));
        Assert.Equal("+919876543210", preview.GetProperty("contacts")[0].GetProperty("value").GetString());
        Assert.Contains("Koramangala", preview.GetProperty("serviceArea").GetProperty("localityNames")
            .EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task A_storefront_draft_without_its_point_previews_no_location_and_no_directions()
    {
        // 0055 ck_point_by_type: a DRAFT may have no point (a rejected flag removes it).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var storefrontId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        var withPoint = await OkJsonAsync(host, ready.Owner.Token, PreviewPath(storefrontId));
        await ExecuteAsync("""
            UPDATE provider.branches SET public_point = NULL, public_address_text = NULL, location_source = NULL,
              location_accuracy_m = NULL, location_confirmed_at = NULL
            WHERE id = @id
            """, storefrontId);

        var withoutPoint = await OkJsonAsync(host, ready.Owner.Token, PreviewPath(storefrontId));

        Assert.True(withPoint.GetProperty("directionsAvailable").GetBoolean());
        Assert.Equal("12, 80 Feet Road",
            withPoint.GetProperty("publicLocation").GetProperty("addressText").GetString());
        Assert.False(withoutPoint.TryGetProperty("publicLocation", out _));
        Assert.False(withoutPoint.GetProperty("directionsAvailable").GetBoolean());
    }

    [Fact]
    public async Task A_service_area_providers_preview_holds_no_point_address_or_distance()
    {
        // LOC-05, LOC-05.3 scanner (ST-040 S-1, ST-053 S-4): a private address with a pincode and a GPS point never
        // reaches the answer. 0055's ck_point_by_type keeps a public point off such a branch; the builder drops one
        // as well (ProfileBuilderTests).
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator.Token);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator.Token,
            ServiceArea(businessId, Home(KoramangalaCentre.Lat, KoramangalaCentre.Lon))));
        var branchId = branch.GetProperty("id").GetGuid();

        var preview = await OkJsonAsync(host, creator.Token, PreviewPath(branchId));

        Assert.Empty(KeysOf(preview).Intersect(LocationKeys));
        Assert.False(preview.TryGetProperty("publicLocation", out _));
        Assert.DoesNotContain(StringValuesOf(preview), value => PrivateValues.Any(value.Contains));
        Assert.DoesNotContain("12.935", preview.GetRawText());
        Assert.DoesNotContain("77.624", preview.GetRawText());
        Assert.Equal("Koramangala", preview.GetProperty("serviceArea").GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Everyone_who_may_not_read_the_branch_gets_the_same_404_and_a_guest_401()
    {
        // S-2's matrix: another business's OWNER, a sibling branch's BRANCH_MANAGER, a CATALOG_EDITOR of this branch
        // (it holds no branch.profile.edit), a customer, an unknown id, an archived branch; DEC-054 item 7.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var siblingId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        var archivedId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Archived Tailoring");
        await ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id", archivedId);
        var other = await ReadyBranchAsync(host);
        var siblingManager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(siblingManager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), siblingId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        var refused = new[]
        {
            (other.Owner.Token, ready.BranchId), (ready.Owner.Token, other.BranchId),
            (siblingManager.Token, ready.BranchId), (editor.Token, ready.BranchId),
            (await host.SignInAsync(), ready.BranchId), (ready.Owner.Token, Guid.NewGuid()),
            (ready.Owner.Token, archivedId)
        };
        foreach (var (token, branchId) in refused)
            await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Get, PreviewPath(branchId), token),
                BranchNotFound);
        var guest = await host.Auth.SendSignedInAsync(HttpMethod.Get, PreviewPath(ready.BranchId), null);

        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        Assert.Equal(ready.BranchId,
            (await OkJsonAsync(host, manager.Token, PreviewPath(ready.BranchId))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task An_archived_business_has_no_preview()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", ready.BusinessId);

        await AssertNotFoundAsync(
            await host.SendAsync(HttpMethod.Get, PreviewPath(ready.BranchId), ready.Owner.Token), BranchNotFound);
    }
}
