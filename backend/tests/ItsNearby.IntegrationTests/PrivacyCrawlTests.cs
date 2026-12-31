using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using static ItsNearby.IntegrationTests.JsonScan;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-085: the privacy crawler the launch list asks for (row B2; 05 §2 T-11, TC-S-07; LOC-05, INV-03): the owner's
/// home is in no public answer, in no row the API stored outside the sealed address, and in no log line. The endpoints
/// come from the host's own list, so the next one fails here until it is crawled. The files people download are
/// <see cref="DataFileBusinessTests"/>; production has the same check every ten minutes (<c>PrivacyCanaryJob</c>).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PrivacyCrawlTests(PostgresFixture database) : PrivacyCrawlTestBase(database)
{
    private const string Search = "GET /v1/search";
    private const string HomePage = "GET /v1/discovery/home";
    private const string OpenApi = "GET /openapi/{documentName}.json";

    /// <summary>The answers that name the shop: were it in none of them, a clean crawl would say nothing.</summary>
    private static readonly string[] AnswersWithTheShop =
    [
        "GET /v1/branches/{branchId}", "GET /v1/branches/{branchId}/offers", "GET /v1/businesses/{businessId}",
        HomePage, "GET /v1/offers/{offerId}", Search, "GET /v1/sitemap/branches"
    ];

    [Fact]
    public async Task No_public_answer_holds_the_owner_s_home()
    {
        var photon = new StandInPhoton();
        await using var host = Host(new RecordingLogger(), photon);
        var shop = await PublicHomeShopAsync(host, photon);

        foreach (var token in new[] { null, await host.SignInAsync() })
        {
            var answers = await CrawlAsync(host, shop, token);

            Assert.Empty(answers.Select(answer => LeakIn(answer, shop)).OfType<string>());
            Assert.Equal(AnswersWithTheShop, answers.Where(answer => Names(answer.Body, shop))
                .Select(answer => answer.Endpoint).Distinct().Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task Every_public_read_is_crawled()
    {
        await using var host = new ProviderApiTestHost(Database);
        var nothing = new HomeShop(new SignedInProvider(Guid.Empty, ""), Guid.Empty, Guid.Empty, Guid.Empty);

        Assert.Equal(ApiEndpoints.Of(host.Auth).Where(ApiEndpoints.IsPublic).Select(ApiEndpoints.Describe)
                .Where(endpoint => !endpoint.StartsWith("POST ", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal),
            PathsOf(nothing).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Nobody_finds_the_shop_by_its_owner_s_address()
    {
        var photon = new StandInPhoton();
        await using var host = Host(new RecordingLogger(), photon);
        var shop = await PublicHomeShopAsync(host, photon);

        foreach (var words in HomeShop.Words.Append(HomeShop.Line1).Append(HomeShop.Pincode))
        {
            var q = Uri.EscapeDataString(words);
            var found = await ReadAsync(host, $"/v1/search?q={q}&{HomeShop.SearchOrigin}");
            var suggested = await ReadAsync(host, $"/v1/search/suggestions?q={Uri.EscapeDataString(words[..5])}");

            Assert.False(Names(found, shop), words);
            Assert.DoesNotContain(HomeShop.Words, word => suggested.Contains(word, StringComparison.OrdinalIgnoreCase));
        }
        // The control: the same customer finds it by what it sells.
        Assert.True(Names(await ReadAsync(host, $"/v1/search?q=table%20fan&{HomeShop.SearchOrigin}"), shop));
    }

    [Fact]
    public async Task Nothing_stored_holds_the_owner_s_home_but_the_sealed_address()
    {
        // Events, jobs and audit rows are what a notification, an export or another module would be made from.
        var photon = new StandInPhoton();
        await using var host = Host(new RecordingLogger(), photon);
        var shop = await PublicHomeShopAsync(host, photon);
        await CrawlAsync(host, shop, await host.SignInAsync());
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        Assert.Empty(await ColumnsHoldingTheHomeAsync(connection));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM provider.branch_private_addresses
            WHERE branch_id = @BranchId AND point_ciphertext IS NOT NULL
            """, new { shop.BranchId }));

        // The control: a leak of each kind, planted and taken back, is found.
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.businesses SET description = 'Ring at marzipan stores' WHERE id = @BusinessId;
            UPDATE provider.service_areas
            SET center_generalized = ST_SetSRID(ST_MakePoint(77.6365, 12.9440), 4326)::geography
            WHERE branch_id = @BranchId;
            UPDATE platform.outbox_events SET payload = '{"lat": 12.94437, "lon": 77.63613}'
            WHERE aggregate_id = @OfferId;
            UPDATE provider.branch_private_addresses
            SET address_ciphertext = convert_to('77 Zebrawood Quarters', 'UTF8') WHERE branch_id = @BranchId;
            """, new { shop.BusinessId, shop.BranchId, shop.OfferId }, transaction);
        Assert.Equal(
        [
            "platform.outbox_events.payload", "provider.branch_private_addresses.address_ciphertext",
            "provider.businesses.description", "provider.service_areas.center_generalized"
        ], (await ColumnsHoldingTheHomeAsync(connection)).Order(StringComparer.Ordinal));
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task No_log_line_holds_the_owner_s_home_phone_or_email()
    {
        // ARC-09.1, at the levels production logs at, with the address on its way to Photon and back.
        var logs = new RecordingLogger();
        var photon = new StandInPhoton();
        await using (var host = Host(logs, photon))
        {
            var shop = await PublicHomeShopAsync(host, photon);
            await CrawlAsync(host, shop, await host.SignInAsync());
        }

        var lines = logs.Entries.Select(entry => $"{entry.Message} {entry.Exception}").ToList();

        Assert.Contains(photon.Asked, query => query.Contains(HomeShop.Line1, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("photon", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lines, line =>
            HomeShop.Words.Append(HomeShop.Phone[3..]).Append(HomeShop.PrivateEmail)
                .Any(secret => line.Contains(secret, StringComparison.OrdinalIgnoreCase))
            // Both of them: one alone can be a duration.
            || (line.Contains(HomeShop.RoundedLatitude, StringComparison.Ordinal)
                && line.Contains(HomeShop.RoundedLongitude, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("GET /v1/localities", """{"items":[{"name":"Near Marzipan"}]}""")]
    [InlineData("GET /v1/localities", """{"items":[{"centroid":{"lat":12.9440,"lon":77.6365}}]}""")]
    [InlineData("GET /v1/localities", """{"items":[{"distanceKm":0.3}]}""")]
    [InlineData(Search, """{"results":[{"branchId":"BRANCH","distanceKm":0.3}]}""")]
    [InlineData(Search, """{"results":[{"branchId":"BRANCH","point":[77.6361,12.9444]}]}""")]
    [InlineData(OpenApi, """{"example":"562199"}""")]
    public void A_planted_leak_is_caught(string endpoint, string body)
    {
        var shop = new HomeShop(new SignedInProvider(Guid.NewGuid(), ""), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid());

        Assert.NotNull(LeakIn(new Answer(endpoint, body.Replace("BRANCH", shop.BranchId.ToString())), shop));
    }

    /// <summary>Each public read, by its route, at paths that lead to the shop where one can.</summary>
    private static Dictionary<string, string[]> PathsOf(HomeShop shop) => new()
    {
        ["* {*path:nonfile}"] = ["/v1/no-such-page"],
        ["GET /health/live"] = ["/health/live"],
        ["GET /health/ready"] = ["/health/ready"],
        [OpenApi] = ["/openapi/v1.json"],
        ["GET /v1/branches/{branchId}"] = [$"/v1/branches/{shop.BranchId}", $"/v1/branches/{shop.BranchId}?lang=kn"],
        ["GET /v1/branches/{branchId}/offers"] = [$"/v1/branches/{shop.BranchId}/offers"],
        ["GET /v1/businesses/{businessId}"] = [$"/v1/businesses/{shop.BusinessId}"],
        ["GET /v1/categories"] = ["/v1/categories", "/v1/categories?q=fan"],
        ["GET /v1/categories/{id:guid}"] = [$"/v1/categories/{ProfileSeed.Plumbing}"],
        ["GET /v1/categories/by-slug/{slug}"] = ["/v1/categories/by-slug/fans"],
        ["GET /v1/category-clusters"] = ["/v1/category-clusters"],
        [HomePage] = [$"/v1/discovery/home?{HomeShop.SearchOrigin}"],
        ["GET /v1/geocode/approximate-area"] = ["/v1/geocode/approximate-area"],
        ["GET /v1/geocode/reverse"] = [$"/v1/geocode/reverse?{HomeShop.SearchOrigin}"],
        ["GET /v1/legal/policies"] = ["/v1/legal/policies"],
        ["GET /v1/localities"] = ["/v1/localities", "/v1/localities?q=kora"],
        ["GET /v1/localities/by-slug/{slug}"] = ["/v1/localities/by-slug/koramangala"],
        ["GET /v1/offers/{offerId}"] = [$"/v1/offers/{shop.OfferId}"],
        [Search] =
        [
            $"/v1/search?q=table%20fan&{HomeShop.SearchOrigin}",
            $"/v1/search?q=kaveri%20home%20repairs&{HomeShop.SearchOrigin}"
        ],
        ["GET /v1/search/suggestions"] = ["/v1/search/suggestions?q=fan", "/v1/search/suggestions?q=kaveri"],
        ["GET /v1/sitemap/branches"] = ["/v1/sitemap/branches"],
        ["GET /v1/sitemap/category-localities"] = ["/v1/sitemap/category-localities"],
        ["GET /v1/sitemap/category-localities/{categorySlug}"] = ["/v1/sitemap/category-localities/fans"],
        ["GET /v2/billing/wallet"] = ["/v2/billing/wallet"]
    };

    /// <summary>The two that answer 404 to everyone: an unknown page, and V2 while it is off (API-01.7).</summary>
    private static readonly string[] NotThere = ["* {*path:nonfile}", "GET /v2/billing/wallet"];

    private static async Task<List<Answer>> CrawlAsync(ProviderApiTestHost host, HomeShop shop, string? token)
    {
        var answers = new List<Answer>();
        foreach (var (endpoint, paths) in PathsOf(shop))
            foreach (var path in paths)
                answers.Add(new Answer(endpoint, await ReadAsync(host, path, token,
                    NotThere.Contains(endpoint) ? HttpStatusCode.NotFound : HttpStatusCode.OK)));
        return answers;
    }

    private static async Task<string> ReadAsync(ProviderApiTestHost host, string path, string? token = null,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        var answer = await host.Auth.SendSignedInAsync(HttpMethod.Get, path, token);
        var body = await answer.Content.ReadAsStringAsync();
        Assert.True(expected == answer.StatusCode, $"{path}: {(int)answer.StatusCode} {body}");
        return body;
    }

    private static bool Names(string body, HomeShop shop) =>
        new[] { shop.BranchId, shop.BusinessId, shop.OfferId }.Any(id => body.Contains(id.ToString()));

    /// <summary>
    /// What an answer gives away, or null. Beside the words, the scanner production's canary uses: a point within
    /// 200 m, or a distance, which a home-visit business never has. A search holds other shops' distances and a list
    /// no others, so only a search is read shop by shop; the OpenAPI document only names fields.
    /// </summary>
    private static string? LeakIn(Answer answer, HomeShop shop)
    {
        var secret = HomeShop.Words.Append(HomeShop.PrivateEmail)
            .FirstOrDefault(word => answer.Body.Contains(word, StringComparison.OrdinalIgnoreCase));
        if (secret is not null) return $"{answer.Endpoint} holds {secret}";
        using var document = JsonDocument.Parse(answer.Body);
        if (StringValuesOf(document.RootElement).Any(HoldsThePincode)) return $"{answer.Endpoint} holds the pincode";
        if (answer.Endpoint == OpenApi) return null;
        var scanner = new CanaryResponseScanner(HomeShop.Words[0], new CanaryProbeOptions(new Uri("http://test"),
            shop.BranchId, HomeShop.Latitude, HomeShop.Longitude, HomeShop.OfferName,
            CanaryProbeOptions.DefaultSearchOffsetMeters, CanaryProbeOptions.DefaultRequestTimeoutSeconds, null));
        var result = answer.Endpoint is Search or HomePage
            ? scanner.Scan(answer.Body, CanaryAnswer.Search)
            : scanner.Scan($$"""{"branchId":"{{shop.BranchId}}","answer":{{answer.Body}}}""", CanaryAnswer.Profile);
        return result == CanaryScanResult.Clean ? null : $"{answer.Endpoint}: {result}";
    }

    // A time's fraction of a second can be any six digits, so a time is no pincode.
    private static bool HoldsThePincode(string value) =>
        value.Contains(HomeShop.Pincode, StringComparison.Ordinal) && !DateTimeOffset.TryParse(value, out _);

    private sealed record Answer(string Endpoint, string Body);
}
