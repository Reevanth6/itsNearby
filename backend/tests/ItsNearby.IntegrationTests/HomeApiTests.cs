using System.Globalization;
using System.Net;
using System.Text.Json;
using ItsNearby.Modules.Search;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.JsonScan;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// <c>GET /v1/discovery/home</c> (API-20.5, ENG-01, SCR-MC-03; ST-119, DEC-104 item 4): the verified businesses within
/// 10 km of the origin as search cards, for guests too; never a phone number, a service-area provider's place or a
/// trace of the caller.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class HomeApiTests(PostgresFixture database) : SearchApiTestBase(database), IAsyncLifetime
{
    private static readonly string Home = string.Create(CultureInfo.InvariantCulture,
        $"/v1/discovery/home?lat={Origin.Lat}&lon={Origin.Lon}");

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>Only one test writes the profile seed; removing it when it isn't there does nothing.</summary>
    public Task DisposeAsync() => DeleteAsync(Database.DataSource);

    [Fact]
    public async Task Only_verified_businesses_within_ten_kilometres_are_shown_the_nearest_first()
    {
        var near = Verified(BranchAt(1, "Sri Lakshmi Electricals", Fans));
        var further = Verified(BranchAt(6, "Ravi Plumbing", Plumbing));
        var tooFar = Verified(BranchAt(12, "Whitefield Kirana", Kirana));
        var unverified = BranchAt(0.5, "Corner Shop", Kirana);
        var offer = Verified(OfferAt(0.2));
        await SeedAsync([offer], [near, further, tooFar, unverified]);
        await using var api = Api();

        var response = await api.CreateClient().GetAsync(Home);

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var cards = NearbyOf(await JsonOfAsync(response));
        Assert.Equal([near.BranchId, further.BranchId], cards.Select(BranchOf));
        Assert.All(cards, card => Assert.Equal(("PROVIDER", true),
            (card.GetProperty("resultKind").GetString(), card.GetProperty("isVerifiedProvider").GetBoolean())));
    }

    [Fact]
    public async Task Where_no_verified_business_is_near_the_list_is_empty()
    {
        await SeedAsync([], [Verified(BranchAt(12, "Whitefield Kirana", Kirana))]);
        await using var api = Api();

        Assert.Empty(NearbyOf(await JsonOfAsync(await api.CreateClient().GetAsync(Home))));
    }

    [Fact]
    public async Task A_provider_who_comes_to_you_shows_that_and_never_a_place() // LOC-05.1
    {
        var homeVisits = Verified(BranchAt(0, "Sharma Home Visits", Plumbing)) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            PublicPoint = null,
            CoverageGeoJson = SquareAround(Origin, 6)
        };
        await SeedAsync([], [homeVisits]);
        await using var api = Api();

        var card = Assert.Single(NearbyOf(await JsonOfAsync(await api.CreateClient().GetAsync(Home))));

        Assert.True(card.GetProperty("coversYourArea").GetBoolean());
        Assert.Empty(KeysOf(card).Intersect(["lat", "lon", "addressText", "distance", "distanceKm", "coverage"]));
    }

    [Fact]
    public async Task A_signed_in_caller_gets_a_guests_answer_with_no_phone_number_and_leaves_no_trace()
    {
        // API-21.0, 05 T-06: a page of shops around any point must not be a list of phone numbers. ENG-02: a visit to
        // the home isn't a search.
        await WriteAsync(Database.DataSource);
        await SeedAsync([], [Verified(BranchAt(1, "Sharma Plumbing", Plumbing)) with
        {
            Id = Guid.Parse(Storefront),
            BranchId = Guid.Parse(Storefront),
            BusinessId = Guid.Parse(MainBusiness)
        }], seedsBranches: false);
        await using var host = new AuthTestHost(Database, settings: UnhurriedSearch.Settings());
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));
        var historyBefore = await SearchHistoryCountAsync();

        var signedIn = await host.SendSignedInAsync(HttpMethod.Get, Home, token);
        var guest = await host.Client.GetAsync(Home);

        var answer = await JsonOfAsync(signedIn);
        Assert.Equal((await JsonOfAsync(guest)).GetRawText(), answer.GetRawText());
        Assert.Equal(Guid.Parse(Storefront), BranchOf(Assert.Single(NearbyOf(answer))));
        Assert.DoesNotContain("primaryPhone", KeysOf(answer));
        Assert.DoesNotContain(StringValuesOf(answer), value => HoldsAPhone(value) || ContactValues.Any(value.Contains));
        Assert.Equal(historyBefore, await SearchHistoryCountAsync());
    }

    [Theory]
    [InlineData("/v1/discovery/home", null)]
    [InlineData("/v1/discovery/home?lat=12.93", "lat and lon must be sent together.")]
    [InlineData("/v1/discovery/home?lat=north&lon=77.62", null)]
    [InlineData("/v1/discovery/home?localityId=0193a000-0000-7000-8fff-0000000000ff",
        "localityId is not a known locality.")]
    public async Task A_home_without_a_known_place_is_a_400_problem(string url, string? detail)
    {
        await using var api = Api();

        var response = await api.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore); // an unreadable number is refused by the exception handler
        var problem = await ProblemOfAsync(response);
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        if (detail is not null) Assert.Equal(detail, problem.GetProperty("detail").GetString());
    }

    private static SearchDocumentFacts Verified(SearchDocumentFacts facts) => facts with { IsVerifiedProvider = true };

    private static List<JsonElement> NearbyOf(JsonElement home) => [.. home.GetProperty("nearby").EnumerateArray()];

    private static Guid BranchOf(JsonElement card) => card.GetProperty("branchId").GetGuid();

    private async Task<int> SearchHistoryCountAsync() =>
        (await QueryAsync<int>("SELECT count(*)::int FROM engagement.search_history")).Single();
}
