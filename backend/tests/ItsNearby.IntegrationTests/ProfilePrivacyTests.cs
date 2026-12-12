using System.Text.Json;
using System.Text.RegularExpressions;
using static ItsNearby.IntegrationTests.JsonResponses;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040, security review S-1: a scanner over the profiles' JSON. A service-area provider's answer has no point,
/// address, pincode, coverage or distance (LOC-05.1), and no answer holds a phone, an email or a field kept from
/// guests (API-21.0, ARC-02.5). The answers are allowlists: any other field name fails (design §3).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class ProfilePrivacyTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly string[] LocationKeys =
        ["lat", "lon", "addressText", "distance", "distanceKm", "pincode", "coverage", "centerGeneralized"];

    private static readonly string[] PrivateKeys =
    [
        "pincode", "legalName", "createdBy", "setBy", "suspensionReason", "websiteUrl", "source",
        "privateAddressId", "phone", "primaryPhone", "email",
    ];

    /// <summary>Seeded values a guest must never see: a pincode, the legal name, the reason, the website.</summary>
    private static readonly string[] PrivateValues =
        ["560034", "560095", "Ramesh Kumar Sharma", "Fraud check", "https://sharma.example", "Call "];

    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task A_service_area_providers_answer_holds_no_location()
    {
        // LOC-05.1 / LOC-05, D008.
        var answer = await GetJsonAsync($"/v1/branches/{ServiceAreaOnly}");

        Assert.Empty(KeysOf(answer).Intersect(LocationKeys));
    }

    [Theory]
    [InlineData($"/v1/branches/{Storefront}")]
    [InlineData($"/v1/branches/{ServiceAreaOnly}")]
    [InlineData($"/v1/branches/{BranchOfClosed}")]
    [InlineData($"/v1/businesses/{MainBusiness}")]
    public async Task No_answer_holds_a_contact_or_a_private_field(string path)
    {
        // API-21.0: the branch has public and non-public phones and an email; the live status's note has a phone.
        var answer = await GetJsonAsync(path);

        Assert.Empty(KeysOf(answer).Intersect(PrivateKeys));
        var values = StringValuesOf(answer).ToList();
        Assert.DoesNotContain(values, value => PhoneShape().IsMatch(value) || value.Contains('@'));
        Assert.DoesNotContain(values, value => ContactValues.Any(value.Contains));
        Assert.DoesNotContain(values, value => PrivateValues.Any(value.Contains));
    }

    [Fact]
    public async Task A_branch_answer_holds_only_the_allowlisted_fields()
    {
        // API-21.1's PublicBranchDto; optional fields appear only when they have a value.
        var storefront = await GetJsonAsync($"/v1/branches/{Storefront}");
        var serviceArea = await GetJsonAsync($"/v1/branches/{ServiceAreaOnly}");
        var closed = await GetJsonAsync($"/v1/branches/{BranchOfClosed}");

        string[] always =
        [
            "id", "businessId", "slug", "name", "nameKn", "businessName", "businessNameKn", "description", "categories",
            "locationType",
            "contacts", "contactAccess", "directionsAvailable", "hours", "isVerifiedProvider", "verifiedAt",
            "managementStatus", "operationalStatus", "ratingSummary", "media", "offersPreview", "lastUpdatedAt",
        ];
        Assert.Equal(Sorted([.. always, "publicLocation", "liveStatus"]), NamesOf(storefront));
        Assert.Equal(Sorted([.. always, "serviceArea"]), NamesOf(serviceArea));
        Assert.Equal(Sorted([.. always, "publicLocation", "staleDataNotice"]), NamesOf(closed));

        Assert.Equal(["addressText", "lat", "lon"], NamesOf(storefront.GetProperty("publicLocation")));
        Assert.Equal(["approxRadiusKm", "localityNames", "summary"], NamesOf(serviceArea.GetProperty("serviceArea")));
        Assert.Equal(["expiresAt", "isCurrent", "setAt", "status"], NamesOf(storefront.GetProperty("liveStatus")));
        Assert.Equal(["id", "name", "nameKn"], NamesOf(storefront.GetProperty("categories")[0]));
        var hours = storefront.GetProperty("hours");
        Assert.Equal(["nextChange", "openNow", "regular", "special"], NamesOf(hours));
        Assert.Equal(["closesAt", "dayOfWeek", "opensAt", "scheduleKind"], NamesOf(hours.GetProperty("regular")[0]));
        Assert.Equal(["closesAt", "dateFrom", "dateTo", "kind", "note", "opensAt"],
            NamesOf(hours.GetProperty("special")[0]));
        Assert.Equal(["at", "isOpenAfter"], NamesOf(hours.GetProperty("nextChange")));
        Assert.Equal(["avg", "count", "histogram"], NamesOf(storefront.GetProperty("ratingSummary")));
        Assert.Equal(["since"], NamesOf(closed.GetProperty("staleDataNotice")));
    }

    [Fact]
    public async Task A_business_answer_holds_only_the_allowlisted_fields()
    {
        // API-21.4.
        var business = await GetJsonAsync($"/v1/businesses/{MainBusiness}");

        Assert.Equal(["branches", "categories", "id", "isVerifiedProvider", "name", "nameKn"], NamesOf(business));
        var branches = business.GetProperty("branches");
        Assert.Equal(["id", "localityName", "locationType", "name", "openNow"], NamesOf(branches[0]));
        Assert.Equal(["id", "localityName", "locationType", "name", "openNow"], NamesOf(branches[1]));
    }

    private async Task<JsonElement> GetJsonAsync(string path)
    {
        await using var factory = CreateFactory(database);
        return await JsonOfAsync(await factory.CreateClient().GetAsync(path));
    }

    private static List<string> NamesOf(JsonElement element) =>
        Sorted(element.EnumerateObject().Select(property => property.Name));

    private static List<string> Sorted(IEnumerable<string> names) => names.Order(StringComparer.Ordinal).ToList();

    /// <summary>Every property name at any depth.</summary>
    private static IEnumerable<string> KeysOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .SelectMany(property => KeysOf(property.Value).Prepend(property.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(KeysOf),
        _ => [],
    };

    /// <summary>Every string value at any depth.</summary>
    private static IEnumerable<string> StringValuesOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => StringValuesOf(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(StringValuesOf),
        JsonValueKind.String => [element.GetString()!],
        _ => [],
    };

    /// <summary>An Indian mobile or Bengaluru landline, with or without +91 (ck_contact_value's shapes).</summary>
    [GeneratedRegex(@"(\+?91)?[6-9][0-9]{9}|(\+?91)?80[0-9]{8}")]
    private static partial Regex PhoneShape();
}
