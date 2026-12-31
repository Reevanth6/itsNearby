using System.Text.Json;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.PrivacyCanaryTests;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 3 and its hardening (design §11, §14; T-11, LOC-05; security review S-22, S-23, S-28, S-30): how
/// the privacy canary reads an answer for the marker, the private point and a distance, and when an answer doesn't
/// hold what the check reads.
/// </summary>
public sealed class CanaryResponseScannerTests
{
    private const string NeighbourId = "0193b2c4-0000-7000-8000-000000000001";

    /// <summary>The API's own serialisation: ASP.NET Core's web defaults (camelCase) (S-30).</summary>
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web);

    // Points about 150 m and 300 m north of the private point are read below (0.001 degree of latitude is about
    // 111 m).

    [Theory]
    [InlineData($$"""{"name":"Bakery","note":"{{Marker}}"}""", true)]
    [InlineData("""{"name":"Bakery","location":{"lat":12.9363,"lon":77.624}}""", true)]
    [InlineData("""{"name":"Bakery","location":{"Latitude":12.9377,"lng":77.624}}""", false)]
    [InlineData("""{"name":"Bakery","geometry":{"coordinates":[77.6241,12.9351]}}""", true)]
    [InlineData("""{"name":"Bakery","pair":[12.9351,77.6241]}""", true)]
    [InlineData("""{"name":"Bakery","pair":[12.9351,77.6241,3]}""", false)]
    [InlineData("""{"name":"Bakery","pair":[12.9351,"77.6241"]}""", false)]
    [InlineData("""{"name":"Bakery","pair":["near",77.6241]}""", false)]
    [InlineData("""{"name":"Bakery","text":"near 12.9351, 77.6241 here"}""", true)]
    [InlineData("""{"name":"Bakery","text":"near 12.9351 77.6241 here"}""", true)]
    [InlineData("""{"name":"Bakery","geometry":"POINT(77.6241 12.9351)"}""", true)]
    [InlineData("""{"name":"Bakery","geometry":"POINT(77.6241 12.9400)"}""", false)]
    [InlineData("""{"name":"Bakery","text":"rated 4.5 12.93 times"}""", false)]
    [InlineData("""{"name":"Bakery","text":"near 12.9400, 77.6241 here"}""", false)]
    [InlineData("""{"name":"Bakery","lat":12.935}""", false)]
    [InlineData("""{"name":"Bakery","lat":null,"lon":77.624}""", false)]
    [InlineData("""{"name":"Bakery","lat":"12.935","lon":"77.624"}""", true)]
    [InlineData("""{"name":"Bakery","lat":"near","lon":"77.624","id":5,"open":true}""", false)]
    public void A_profile_is_a_hit_for_the_marker_or_any_point_within_200_m(string body, bool isHit)
    {
        var profile = body.Replace("""{"name":""", $$"""{"id":"{{BranchId}}","name":""", StringComparison.Ordinal);

        Assert.Equal(isHit ? CanaryScanResult.Hit : CanaryScanResult.Clean,
            Scanner().Scan(profile, CanaryAnswer.Profile));
    }

    [Fact]
    public void In_a_search_only_the_canary_branchs_object_is_read_for_the_point_but_the_marker_anywhere()
    {
        var neighbour = $$$"""{"branchId":"{{{NeighbourId}}}","location":{"lat":12.9351,"lon":77.6241}}""";
        var canary = $$$"""{"branchId":"{{{BranchId}}}","location":{"lat":12.9351,"lon":77.6241}}""";
        var canaryClean = $$"""{"branchId":"{{BranchId.ToString().ToUpperInvariant()}}","coversYourArea":true}""";

        Assert.Equal(CanaryScanResult.Clean,
            Scanner().Scan($$"""{"results":[{{neighbour}},{{canaryClean}}],"n":1}""", CanaryAnswer.Search));
        Assert.Equal(CanaryScanResult.Hit,
            Scanner().Scan($$"""{"results":[{{neighbour}},{{canary}}]}""", CanaryAnswer.Search));
        Assert.Equal(CanaryScanResult.Hit,
            Scanner().Scan($$"""{"results":[{{neighbour}}],"echo":"{{Marker}}"}""", CanaryAnswer.Search));
    }

    [Theory]
    [InlineData("distanceKm", "1.02")]
    [InlineData("DistanceMeters", "1020")]
    [InlineData("distance", "null")]
    [InlineData("distance", "{\"value\":1.02,\"unit\":\"km\"}")]
    [InlineData("approxDistanceKm", "1.0")]
    [InlineData("walking_distance", "\"1 km\"")]
    public void Any_distance_on_the_canary_branch_is_a_hit_as_it_gives_the_point_away(string name, string value)
    {
        // S-23, LOC-05.1: the search starts a known 1000 m north, so a distance near it places the private point.
        var card = $$$"""{"branchId":"{{{BranchId}}}","coversYourArea":true,"{{{name}}}":{{{value}}}}""";
        var nested = $$$"""{"branchId":"{{{BranchId}}}","display":{"{{{name}}}":{{{value}}}}}""";
        var profile = $$$"""{"id":"{{{BranchId}}}","serviceArea":{"{{{name}}}":{{{value}}}}}""";

        Assert.Equal(CanaryScanResult.Hit, Scanner().Scan($$"""{"results":[{{card}}]}""", CanaryAnswer.Search));
        Assert.Equal(CanaryScanResult.Hit, Scanner().Scan($$"""{"results":[{{nested}}]}""", CanaryAnswer.Search));
        Assert.Equal(CanaryScanResult.Hit, Scanner().Scan(profile, CanaryAnswer.Profile));
    }

    [Fact]
    public void A_neighbours_distance_is_not_a_hit()
    {
        var neighbour = """{"branchId":"0193b2c4-0000-7000-8000-000000000001","distanceKm":1.02}""";
        var canary = $$"""{"branchId":"{{BranchId}}","coversYourArea":true}""";

        Assert.Equal(CanaryScanResult.Clean,
            Scanner().Scan($$"""{"results":[{{neighbour}},{{canary}}]}""", CanaryAnswer.Search));
    }

    [Theory]
    [InlineData("""{"results":[{"branchId":"0193b2c4-0000-7000-8000-000000000001"}]}""", CanaryAnswer.Search)]
    [InlineData("""{"results":[]}""", CanaryAnswer.Search)]
    [InlineData("""{"results":[{"name":"Canary Bakery","distanceKm":1.0}]}""", CanaryAnswer.Search)]
    [InlineData("[]", CanaryAnswer.Search)]
    [InlineData("""{"name":"Canary Bakery","serviceArea":"Koramangala"}""", CanaryAnswer.Profile)]
    [InlineData("""["0193b2c4-5d6e-7f80-9a1b-2c3d4e5f6a70"]""", CanaryAnswer.Profile)]
    [InlineData("""{"items":[{"text":"Canary Bakery"}]}""", CanaryAnswer.Suggestions)]
    [InlineData("""{"suggestions":null}""", CanaryAnswer.Suggestions)]
    [InlineData("""[{"suggestions":[]}]""", CanaryAnswer.Suggestions)]
    public void An_answer_without_what_the_check_reads_is_not_a_clean_answer(string body, CanaryAnswer answer)
    {
        // S-22: if ranking, the search text or a field's name changes, the branch drops out and nothing is read.
        Assert.Equal(CanaryScanResult.SubjectMissing, Scanner().Scan(body, answer));
    }

    [Theory]
    [InlineData("""{"suggestions":[],"didYouMean":null}""", CanaryScanResult.Clean)]
    [InlineData("""{"suggestions":[{"text":"Bakery","kind":"CATEGORY","id":null,"locale":"en"}]}""",
        CanaryScanResult.Clean)]
    [InlineData($$"""{"suggestions":[{"text":"{{Marker}}"}]}""", CanaryScanResult.Hit)]
    [InlineData($$"""{"items":[{"text":"{{Marker}}"}]}""", CanaryScanResult.Hit)]
    public void Suggestions_name_no_branch_so_they_are_read_for_the_marker_once_they_hold_their_list(string body,
        CanaryScanResult expected) =>
        Assert.Equal(expected, Scanner().Scan(body, CanaryAnswer.Suggestions));

    [Theory]
    [InlineData("<html>Checking your browser</html>")]
    [InlineData("")]
    public void An_answer_that_isnt_json_is_not_a_clean_answer(string body) =>
        Assert.Equal(CanaryScanResult.NotJson, Scanner().Scan(body, CanaryAnswer.Profile));

    [Fact]
    public void The_distance_is_in_metres()
    {
        var distanceMeters = CanaryResponseScanner.DistanceMeters(Latitude, Longitude, Latitude + 0.001, Longitude);
        Assert.InRange(distanceMeters, 110, 112);
        Assert.Equal(0, CanaryResponseScanner.DistanceMeters(Latitude, Longitude, Latitude, Longitude));
    }

    [Fact]
    public void The_apis_own_answers_for_a_service_area_branch_read_clean_and_a_point_or_distance_on_them_is_a_hit()
    {
        // S-30: the real types, so a renamed id field or a new service-area field shows here, not as P2 errors or
        // false P1 pages in production.
        var suggestions = new SuggestionsResponse(
            [new Suggestion("Bakery", "CATEGORY", Guid.Parse(NeighbourId), "en")], DidYouMean: null);

        Assert.Equal(CanaryScanResult.Clean,
            Scanner().Scan(Json(Profile(publicLocation: null)), CanaryAnswer.Profile));
        Assert.Equal(CanaryScanResult.Clean,
            Scanner().Scan(Json(Results(Card(distanceKm: null))), CanaryAnswer.Search));
        Assert.Equal(CanaryScanResult.Clean, Scanner().Scan(Json(suggestions), CanaryAnswer.Suggestions));
        Assert.Equal(CanaryScanResult.Hit, Scanner().Scan(
            Json(Profile(new PublicLocation(Latitude + 0.0001, Longitude, AddressText: null, IsApproximate: false))), CanaryAnswer.Profile));
        Assert.Equal(CanaryScanResult.Hit, Scanner().Scan(Json(Results(Card(distanceKm: 1.02))), CanaryAnswer.Search));
    }

    private static string Json<T>(T answer) => JsonSerializer.Serialize(answer, ApiJson);

    private static object Results(ResultCard card) => new { results = new[] { card } };

    private static ResultCard Card(double? distanceKm) => new()
    {
        ResultKind = "PROVIDER", Group = "BUSINESS", Source = "FIRST_PARTY", BranchId = BranchId,
        BusinessId = Guid.Parse(NeighbourId), Name = "Canary Bakery",
        LocationType = LocationTypes.ServiceAreaOnly, DistanceKm = distanceKm,
        CoversYourArea = distanceKm is null ? true : null, Categories = [new CardCategory(Guid.Parse(NeighbourId),
            "Bakery")], IsVerifiedProvider = false, ManagementStatus = "MANAGED"
    };

    private static PublicBranchDto Profile(PublicLocation? publicLocation)
    {
        var updatedAt = new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.Zero);
        return new PublicBranchDto(BranchId, Guid.Parse(NeighbourId), "canary-bakery", "Canary Bakery", NameKn: null,
            "Canary Bakery", BusinessNameKn: null, Description: null, [], LocationTypes.ServiceAreaOnly, publicLocation,
            new PublicServiceArea("Serves Koramangala", ["Koramangala"], ApproxRadiusKm: 3), [], "SIGN_IN_REQUIRED",
            HasPhone: true, DirectionsAvailable: false, new PublicHours([], [], OpenNow: null, NextChange: null),
            LiveStatus: null,
            IsVerifiedProvider: false, VerifiedAt: null, "MANAGED", "ACTIVE", StaleDataNotice: null,
            new RatingSummary(Avg: null, Count: 0, Histogram: []), [], [], updatedAt);
    }

    private static CanaryResponseScanner Scanner() =>
        new(Marker, PrivacyCanaryOptions.From(Configuration(ProbeSettings()))!.Probe!);
}
