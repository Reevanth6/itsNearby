using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040: the public branch profile (API-21.1) and business profile (API-21.4) against the migrated database:
/// who sees what (design §3), hours and live status (01 §4.6-4.7), the guest contact variant (API-21.0) and
/// <c>Cache-Control: no-store</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProfileApiTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task A_public_storefront_has_its_profile()
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/branches/{Storefront}");

        var profile = await JsonOfAsync(response);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(Storefront, profile.GetProperty("id").GetString());
        Assert.Equal(MainBusiness, profile.GetProperty("businessId").GetString());
        Assert.Equal("st040-sharma-plumbing", profile.GetProperty("slug").GetString());
        Assert.Equal("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ", profile.GetProperty("nameKn").GetString());
        Assert.Equal("Sharma Plumbing", profile.GetProperty("businessName").GetString());
        Assert.Equal("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", profile.GetProperty("businessNameKn").GetString());
        var location = profile.GetProperty("publicLocation");
        Assert.Equal(12.9352, location.GetProperty("lat").GetDouble(), 6);
        Assert.Equal(77.6245, location.GetProperty("lon").GetDouble(), 6);
        Assert.Equal("12, 80 Feet Road", location.GetProperty("addressText").GetString());
        Assert.False(location.GetProperty("isApproximate").GetBoolean());
        Assert.False(profile.TryGetProperty("serviceArea", out _));
        var category = profile.GetProperty("categories")[0];
        Assert.Equal(Plumbing, category.GetProperty("id").GetString());
        Assert.Equal("Plumbing", category.GetProperty("name").GetString());
        Assert.True(profile.GetProperty("isVerifiedProvider").GetBoolean());
        Assert.Equal("2026-11-14T06:30:00Z", profile.GetProperty("verifiedAt").GetString());
    }

    [Fact]
    public async Task A_storefront_found_from_its_address_says_its_point_is_approximate()
    {
        // 01 §4.4, ST-051 UX §12: a point geocoded from the address, not the owner's GPS, shows as "~".
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE provider.branches SET location_source = 'GEOCODED_ADDRESS' WHERE id = @Storefront::uuid",
                new { Storefront });
        await using var factory = CreateFactory(database);

        var profile = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/branches/{Storefront}"));

        Assert.True(profile.GetProperty("publicLocation").GetProperty("isApproximate").GetBoolean());
    }

    [Fact]
    public async Task A_storefront_shows_its_hours_and_its_current_live_status()
    {
        // 01 §4.6-4.7: Monday noon, open 09:00-21:00; the status was set an hour ago for 4 hours (AC-PROV-06).
        await using var factory = CreateFactory(database);

        var profile = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/branches/{Storefront}"));

        var hours = profile.GetProperty("hours");
        Assert.Equal(7, hours.GetProperty("regular").GetArrayLength());
        Assert.Equal("09:00", hours.GetProperty("regular")[0].GetProperty("opensAt").GetString());
        var christmas = hours.GetProperty("special")[0];
        Assert.Equal("2026-12-25", christmas.GetProperty("dateFrom").GetString());
        Assert.Equal("CLOSED", christmas.GetProperty("kind").GetString());
        Assert.Equal("Christmas", christmas.GetProperty("note").GetString());
        Assert.True(hours.GetProperty("openNow").GetBoolean());
        Assert.Equal("2026-12-14T15:30:00Z", hours.GetProperty("nextChange").GetProperty("at").GetString());
        var liveStatus = profile.GetProperty("liveStatus");
        Assert.Equal("AVAILABLE", liveStatus.GetProperty("status").GetString());
        Assert.True(liveStatus.GetProperty("isCurrent").GetBoolean());
        Assert.Equal("2026-12-14T09:30:00Z", liveStatus.GetProperty("expiresAt").GetString());
        Assert.Equal("2026-12-14T05:30:00Z", profile.GetProperty("lastUpdatedAt").GetString());
    }

    [Fact]
    public async Task Every_reader_gets_the_guest_contact_variant()
    {
        // API-21.0, ADR-12: until ST-041 nobody gets a phone, even where the branch has public ones.
        await using var factory = CreateFactory(database);

        var profile = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/branches/{Storefront}"));

        Assert.Equal(0, profile.GetProperty("contacts").GetArrayLength());
        Assert.Equal("SIGN_IN_REQUIRED", profile.GetProperty("contactAccess").GetString());
        Assert.False(profile.GetProperty("directionsAvailable").GetBoolean());
    }

    [Fact]
    public async Task A_service_area_provider_shows_its_area_and_hours_open_all_day()
    {
        // LOC-05: locality names and whole km, no location; SERVICE hours 00:00-24:00 every day (01 §4.6).
        await using var factory = CreateFactory(database);

        var profile = await JsonOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/branches/{ServiceAreaOnly}?lang=kn"));

        Assert.False(profile.TryGetProperty("publicLocation", out _));
        var area = profile.GetProperty("serviceArea");
        Assert.Equal(["ಕೋರಮಂಗಲ"], StringsOf(area.GetProperty("localityNames")));
        Assert.Equal("ಕೋರಮಂಗಲ", area.GetProperty("summary").GetString());
        Assert.Equal(3, area.GetProperty("approxRadiusKm").GetInt32());
        var hours = profile.GetProperty("hours");
        Assert.Equal("24:00", hours.GetProperty("regular")[0].GetProperty("closesAt").GetString());
        Assert.True(hours.GetProperty("openNow").GetBoolean());
        Assert.Equal(JsonValueKind.Null, hours.GetProperty("nextChange").ValueKind);
        Assert.False(profile.TryGetProperty("liveStatus", out _));
    }

    [Fact]
    public async Task A_temporarily_closed_unmanaged_listing_is_closed_stale_and_without_live_status()
    {
        // 01 §4.6 priority 1, D036, D037: still visible, never open, its status hidden, its data marked stale.
        await using var factory = CreateFactory(database);

        var profile = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/branches/{BranchOfClosed}"));

        Assert.Equal("TEMPORARILY_CLOSED", profile.GetProperty("operationalStatus").GetString());
        Assert.Equal("UNMANAGED", profile.GetProperty("managementStatus").GetString());
        Assert.False(profile.GetProperty("hours").GetProperty("openNow").GetBoolean());
        Assert.False(profile.TryGetProperty("liveStatus", out _));
        Assert.Equal("2026-11-14T06:30:00Z",
            profile.GetProperty("staleDataNotice").GetProperty("since").GetString());
    }

    [Theory]
    [InlineData(HiddenBranch)]
    [InlineData(ArchivedBranch)]
    [InlineData(DraftBranch)]
    [InlineData(BranchOfSuspended)]
    [InlineData(BranchOfHidden)]
    [InlineData(BranchOfArchived)]
    [InlineData("0194c040-0000-7000-8000-0000000000ff")]   // no such branch
    [InlineData("not-a-uuid")]
    public async Task A_branch_that_is_not_public_is_not_found_like_one_that_does_not_exist(string branchId)
    {
        // Design §3, security review ST-040: one answer, so nobody learns that a hidden listing exists.
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/branches/{branchId}");

        await AssertNotFoundAsync(response);
    }

    [Fact]
    public async Task A_business_lists_its_public_branches_by_name_with_open_now()
    {
        // API-21.4, PROV-04.2: hidden, archived and draft branches are left out; "Home Visits" sorts first.
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/businesses/{MainBusiness}");

        var business = await JsonOfAsync(response);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("Sharma Plumbing", business.GetProperty("name").GetString());
        Assert.Equal("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", business.GetProperty("nameKn").GetString());
        Assert.True(business.GetProperty("isVerifiedProvider").GetBoolean());
        Assert.Equal(Plumbing, business.GetProperty("categories")[0].GetProperty("id").GetString());
        var branches = business.GetProperty("branches").EnumerateArray().ToList();
        Assert.Equal([ServiceAreaOnly, Storefront], branches.Select(branch => branch.GetProperty("id").GetString()));
        Assert.Equal("SERVICE_AREA_ONLY", branches[0].GetProperty("locationType").GetString());
        Assert.Equal("Koramangala", branches[1].GetProperty("localityName").GetString());
        Assert.All(branches, branch => Assert.True(branch.GetProperty("openNow").GetBoolean()));
    }

    [Fact]
    public async Task A_business_lists_at_most_50_branches()
    {
        // PROV-04.2: 50 more branches named "Branch 01".."Branch 50" sort before the seeded two and fill the list.
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO provider.branches (id, business_id, name, location_type, public_point, status)
                SELECT ('0194c040-0000-7000-8001-' || lpad(n::text, 12, '0'))::uuid, @MainBusiness::uuid,
                       'Branch ' || lpad(n::text, 2, '0'), 'STOREFRONT', ST_GeogFromText('POINT(77.6 12.9)'),
                       'PUBLISHED'
                FROM generate_series(1, 50) AS n
                """, new { MainBusiness });
        }

        await using var factory = CreateFactory(database);

        var business = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/businesses/{MainBusiness}"));

        var names = business.GetProperty("branches").EnumerateArray()
            .Select(branch => branch.GetProperty("name").GetString()).ToList();
        Assert.Equal(Enumerable.Range(1, 50).Select(number => $"Branch {number:D2}"), names);
    }

    [Fact]
    public async Task A_closed_business_lists_its_branches_as_closed()
    {
        await using var factory = CreateFactory(database);

        var business = await JsonOfAsync(await factory.CreateClient().GetAsync($"/v1/businesses/{ClosedBusiness}"));

        Assert.False(business.GetProperty("branches")[0].GetProperty("openNow").GetBoolean());
    }

    [Theory]
    [InlineData(SuspendedBusiness)]
    [InlineData(HiddenBusiness)]
    [InlineData(ArchivedBusiness)]
    [InlineData("0194c040-0000-7000-8000-0000000000ff")]
    [InlineData("not-a-uuid")]
    public async Task A_business_that_is_not_public_is_not_found(string businessId)
    {
        await using var factory = CreateFactory(database);

        var response = await factory.CreateClient().GetAsync($"/v1/businesses/{businessId}");

        await AssertNotFoundAsync(response);
    }

    /// <summary>The same status, code and detail for every hidden case; only the correlation id differs.</summary>
    private static async Task AssertNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.Equal("not_found", problem.GetProperty("code").GetString());
        Assert.Equal("No such listing.", problem.GetProperty("detail").GetString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
