using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Dapper;
using ItsNearby.Adapters.Photon;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-085 (05 §2 T-11, TC-S-07; LOC-05): a public home-visit business whose owner gave their home address, with words
/// and a point nothing else in the database has, made through the endpoints an owner uses, so every place the API
/// writes to on the way (events, audit, stored answers, search documents) has had its chance to keep them.
/// </summary>
public abstract class PrivacyCrawlTestBase(PostgresFixture database) : OfferIndexingTestBase(database), IAsyncLifetime
{
    private const string PhotonHost = "photon.test";

    private readonly List<Guid> _businesses = [];

    /// <summary>
    /// No other test's documents are in an answer. As every search test does (developer notes, ST-030): each empties
    /// these tables before it starts, and none may rely on what another left in them. <c>PostgresCollection</c> runs
    /// its tests one at a time, so none is reading them meanwhile.
    /// </summary>
    async Task IAsyncLifetime.InitializeAsync() =>
        await ExecuteAsync("DELETE FROM search.search_documents; DELETE FROM search.search_index_state;");

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync(); // OfferApiTestBase's: the public businesses are archived
        // What a test searched for is kept as the searcher's words, and isn't a leak for the next test to find.
        await ExecuteAsync("""
            DELETE FROM search.search_documents WHERE business_id = ANY(@ids);
            DELETE FROM search.search_index_state;
            DELETE FROM search.zero_result_searches WHERE normalized_query ILIKE ANY(@words);
            DELETE FROM search.query_interpretations WHERE raw_query ILIKE ANY(@words);
            """, new
        {
            ids = _businesses.ToArray(),
            words = HomeShop.Words.Append(HomeShop.Pincode).Select(word => $"%{word}%").ToArray()
        });
    }

    /// <summary>
    /// The API as it runs in production where the address goes through it: the real Photon client over a stand-in
    /// server, and every line it logs at its own levels kept in <paramref name="logs"/>.
    /// </summary>
    private protected ProviderApiTestHost Host(RecordingLogger logs, StandInPhoton photon) => new(Database,
        UnhurriedSearch.Settings(("Adapters:Geocoder:Provider", PhotonOptions.ProviderName),
            ("Adapters:Geocoder:Photon:BaseUrl", $"http://{PhotonHost}:2322/")),
        new TestHostOverrides(Services: services =>
        {
            services.AddSingleton<ILoggerProvider>(new RecordingProvider(logs));
            services.AddHttpClient(PhotonOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => photon);
        }));

    private protected async Task<HomeShop> PublicHomeShopAsync(ProviderApiTestHost host, StandInPhoton photon)
    {
        var owner = await host.SignInAsUserAsync();
        var businessId = Guid.Parse(await host.CreateDraftAsync(owner.Token, HomeShop.BusinessName));
        _businesses.Add(businessId);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner.Token,
            ServiceArea(businessId.ToString(), HomeShop.Address())));
        var branchId = branch.GetProperty("id").GetGuid();
        await LookUpAsync(host, owner.Token, photon);
        // An edit takes another path than a create; both send the point.
        await PatchedAsync(host, owner.Token, branch, new { privateAddress = HomeShop.Address() });
        await FillAsync(host, owner.Token, branchId);
        await GrantAsync(owner.UserId, "OWNER", businessId.ToString(), null);
        await ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'VERIFIED', management_status = 'MANAGED'
            WHERE id = @businessId
            """, new { businessId });
        await PublishAsync(host, owner.Token, branchId);
        await MakePublicAsync(businessId, branchId); // so the base archives it

        var fan = await FanAsync(branchId, name: HomeShop.OfferName, brand: null, model: null);
        fan["publish"] = true;
        var offerId = (await CreatedOfferAsync(host, owner.Token, fan)).GetProperty("id").GetGuid();
        await DeliverOfferEventAsync(offerId);
        await DeliverAsync(ProviderEvents.BranchUpdated, branchId, payloadJson: await ScalarAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = 'BranchUpdated' AND aggregate_id = @branchId ORDER BY id DESC LIMIT 1
            """, new { branchId }));
        await RunReindexJobsAsync();
        return new HomeShop(owner, businessId, branchId, offerId);
    }

    /// <summary>The address looked up by its owner twice: once found, once with Photon answering 502.</summary>
    private static async Task LookUpAsync(ProviderApiTestHost host, string token, StandInPhoton photon)
    {
        var address = new
        {
            line1 = HomeShop.Line1, landmark = HomeShop.Landmark, localityId = ProfileSeed.Koramangala,
            pincode = HomeShop.Pincode
        };
        var found = await host.SendAsync(HttpMethod.Post, "/v1/provider/geo/geocode-address", token, address);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        photon.IsDown = true;
        var failed = await host.SendAsync(HttpMethod.Post, "/v1/provider/geo/geocode-address", token,
            new { line1 = HomeShop.Line1 + " A", address.landmark, address.localityId, address.pincode });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        photon.IsDown = false;
    }

    private static async Task FillAsync(ProviderApiTestHost host, string token, Guid branchId)
    {
        foreach (var (set, body) in new[]
                 {
                     ("service-areas", ShopRequests.Areas), ("hours", ShopRequests.Hours),
                     ("contacts", new
                     {
                         contacts = new object[]
                         {
                             new { kind = "PHONE", value = HomeShop.Phone, isPrimary = true },
                             new { kind = "EMAIL", value = HomeShop.PrivateEmail, isPrimary = true, isPublic = false }
                         }
                     })
                 })
        {
            var filled = await PutAsync(host, token, await ReadAsync(host, token, branchId), set, body);
            Assert.True(filled.IsSuccessStatusCode, $"{set}: {await filled.Content.ReadAsStringAsync()}");
        }
    }

    private static async Task PublishAsync(ProviderApiTestHost host, string token, Guid branchId)
    {
        var version = (await ReadAsync(host, token, branchId)).GetProperty("version").GetInt32();
        var published = await host.SendAsync(HttpMethod.Post, $"{Branches}/{branchId}/publish", token, null,
            new Dictionary<string, string>
            {
                ["If-Match"] = $"\"{version}\"", ["Idempotency-Key"] = Guid.NewGuid().ToString()
            });
        Assert.True(published.IsSuccessStatusCode, await published.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Every column, of every table there is, in which a row holds the address's words, or a point (or the middle of
    /// an area) within 200 m of the home (T-11).
    /// </summary>
    private protected static async Task<List<string>> ColumnsHoldingTheHomeAsync(NpgsqlConnection connection)
    {
        var columns = (await connection.QueryAsync<StoredColumn>("""
            SELECT quote_ident(c.table_schema) || '.' || quote_ident(c.table_name) AS table,
                   quote_ident(c.column_name) AS name, c.udt_name AS type
            FROM information_schema.columns c
            JOIN information_schema.tables t USING (table_schema, table_name)
            WHERE t.table_type = 'BASE TABLE' AND c.table_schema NOT IN ('pg_catalog', 'information_schema')
            ORDER BY 1, 2
            """)).ToList();
        var holding = new List<string>();
        foreach (var column in columns)
            if (await connection.ExecuteScalarAsync<bool>(
                    $"SELECT EXISTS (SELECT 1 FROM {column.Table} t WHERE {HoldsTheHome(column)})", new
                    {
                        words = HomeShop.Words.Select(word => $"%{word}%").ToArray(),
                        bytes = HomeShop.Words.Select(Encoding.UTF8.GetBytes).ToArray(),
                        latitude = $"%{HomeShop.RoundedLatitude}%", longitude = $"%{HomeShop.RoundedLongitude}%",
                        lat = HomeShop.Latitude, lon = HomeShop.Longitude
                    }))
                holding.Add($"{column.Table}.{column.Name}");
        return holding;
    }

    private static string HoldsTheHome(StoredColumn column) => column.Type switch
    {
        "geography" or "geometry" => $"""
            ST_DWithin(ST_Centroid(t.{column.Name}::geometry)::geography,
              ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography, 200)
            """,
        "bytea" => $"EXISTS (SELECT 1 FROM unnest(@bytes) AS word WHERE position(word IN t.{column.Name}) > 0)",
        _ => $"""
            t.{column.Name}::text ILIKE ANY(@words)
              OR (t.{column.Name}::text LIKE @latitude AND t.{column.Name}::text LIKE @longitude)
            """
    };

    private sealed record StoredColumn(string Table, string Name, string Type);
}

/// <summary>A public business run from its owner's home, and what of it nobody else may learn (LOC-05).</summary>
internal sealed record HomeShop(SignedInProvider Owner, Guid BusinessId, Guid BranchId, Guid OfferId)
{
    public const string BusinessName = "Kaveri Home Repairs";
    public const string OfferName = "Bajaj table fan";
    public const string Line1 = "77 Zebrawood Quarters";
    public const string Landmark = "Behind Marzipan Stores";
    public const string Pincode = "562199";
    public const string Phone = "+919845077123";
    public const string PrivateEmail = "quokka.owner@example.in";

    /// <summary>Some 900 m from the centre of any locality in the gazetteer, since those are public.</summary>
    public const double Latitude = 12.94437;

    public const double Longitude = 77.63613;

    /// <summary>The point as a log line may round it (ARC-09.1): still the street.</summary>
    public const string RoundedLatitude = "12.944";

    public const string RoundedLongitude = "77.636";

    /// <summary>A customer 300 m north, just outside the 200 m that count as the home.</summary>
    public const string SearchOrigin = "lat=12.94707&lon=77.63613";

    /// <summary>One word of each line; nothing else in the database or the code has them.</summary>
    public static readonly string[] Words = ["Zebrawood", "Quillfeather", "Marzipan"];

    public static object Address() => new
    {
        line1 = Line1, line2 = "Quillfeather Lane", landmark = Landmark, pincode = Pincode, lat = Latitude,
        lon = Longitude
    };
}

/// <summary>A Photon that finds every address at the home, or answers 502, and keeps what it was asked.</summary>
internal sealed class StandInPhoton : HttpMessageHandler
{
    private const string AtTheHome = """
        {"type":"FeatureCollection","features":[{"type":"Feature",
          "geometry":{"type":"Point","coordinates":[77.63613,12.94437]},
          "properties":{"type":"house","name":"77 Zebrawood Quarters"}}]}
        """;

    public bool IsDown { get; set; }

    public ConcurrentQueue<string> Asked { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Asked.Enqueue(Uri.UnescapeDataString(request.RequestUri!.Query));
        return Task.FromResult(IsDown
            ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(AtTheHome, Encoding.UTF8, "application/json")
            });
    }
}
