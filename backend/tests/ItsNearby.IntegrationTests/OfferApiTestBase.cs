using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1: what the offer API tests share (API-50.3 to API-50.5). Offers can't be deleted (migration 0056's
/// guard), so every test makes its own business and branch, as the branch tests do.
/// </summary>
public abstract class OfferApiTestBase(PostgresFixture database) : BranchApiTestBase(database), IAsyncLifetime
{
    protected const string Offers = "/v1/provider/offers";

    /// <summary>The businesses a test made public, archived when it ends.</summary>
    private readonly List<Guid> _publicBusinesses = [];

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>
    /// A business a test made public would show in other tests' public lists and duplicate checks (lesson "test cleanup
    /// removes every row the code under test writes"), so it is archived: it leaves every public view.
    /// </summary>
    public Task DisposeAsync() => _publicBusinesses.Count == 0
        ? Task.CompletedTask
        : ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now() WHERE id = ANY(@ids)
            """, new { ids = _publicBusinesses.ToArray() });

    /// <summary>A branch and who may write its offers: its draft's creator, and the OWNER once there is one.</summary>
    private protected sealed record OfferBranch(SignedInProvider Creator, SignedInProvider Owner, Guid BusinessId,
        Guid BranchId)
    {
        public string BusinessIdText => BusinessId.ToString();
    }

    /// <summary>
    /// A service-area branch of a draft business, at <see cref="BranchApiTestBase.Home"/> unless a private address is
    /// given: its creator writes offers (S-13's open draft).
    /// </summary>
    private protected async Task<OfferBranch> DraftBranchAsync(ProviderApiTestHost host, object? privateAddress = null)
    {
        var creator = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator.Token);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator.Token,
            ServiceArea(businessId, privateAddress ?? Home())));
        return new OfferBranch(creator, creator, Guid.Parse(businessId), branch.GetProperty("id").GetGuid());
    }

    /// <summary>
    /// A branch of a VERIFIED, MANAGED business run by its OWNER (S-14), as a claim approval leaves it.
    /// </summary>
    private protected async Task<OfferBranch> ManagedBranchAsync(ProviderApiTestHost host,
        object? privateAddress = null)
    {
        var draft = await DraftBranchAsync(host, privateAddress);
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", draft.BusinessIdText, null);
        await ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'VERIFIED', management_status = 'MANAGED'
            WHERE id = @id
            """, new { id = draft.BusinessId });
        return draft with { Owner = owner };
    }

    /// <summary>
    /// A managed branch made public (business and branch PUBLISHED), so its published offers reach
    /// <c>catalog.v_public_offers</c>.
    /// </summary>
    private protected async Task<OfferBranch> PublicBranchAsync(ProviderApiTestHost host,
        object? privateAddress = null)
    {
        var branch = await ManagedBranchAsync(host, privateAddress);
        await MakePublicAsync(branch.BusinessId, branch.BranchId);
        return branch;
    }

    /// <summary>The business and one of its branches PUBLISHED, archived again when the test ends.</summary>
    private protected async Task MakePublicAsync(Guid businessId, Guid branchId)
    {
        _publicBusinesses.Add(businessId);
        await ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'PUBLISHED' WHERE id = @businessId;
            UPDATE provider.branches SET status = 'PUBLISHED', published_at = now() WHERE id = @branchId;
            """, new { businessId, branchId });
    }

    /// <summary>
    /// A branch and its sibling of a VERIFIED, MANAGED business with an OWNER (S-14): the sibling is made while the
    /// draft is open, then the claim's outcome is set as <see cref="ManagedBranchAsync"/> sets it.
    /// </summary>
    private protected async Task<(OfferBranch Branch, Guid Sibling)> ManagedPairAsync(ProviderApiTestHost host)
    {
        var draft = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, draft);
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", draft.BusinessIdText, null);
        await ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'VERIFIED', management_status = 'MANAGED'
            WHERE id = @id
            """, new { id = draft.BusinessId });
        return (draft with { Owner = owner }, sibling);
    }

    /// <summary>A second branch of the same business, made by its creator while the draft is open.</summary>
    private protected async Task<Guid> SiblingBranchAsync(ProviderApiTestHost host, OfferBranch branch)
    {
        var sibling = await CreatedAsync(await host.PostAsync(Branches, branch.Creator.Token,
            ServiceArea(branch.BusinessIdText, Home())));
        return sibling.GetProperty("id").GetGuid();
    }

    protected async Task<Guid> CategoryAsync(string slug)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<Guid>("SELECT id FROM taxonomy.categories WHERE slug = @slug",
            new { slug });
    }

    /// <summary>
    /// The first category on the migrated catalog whose <c>profile</c> meets the condition and that is shown: a hidden
    /// one is refused before its rules are asked (BUG-103).
    /// </summary>
    protected Task<Guid> ShownCategoryAsync(string condition) => ScalarAsync<Guid>($"""
        SELECT category.id FROM taxonomy.category_profiles profile
        JOIN taxonomy.categories category ON category.id = profile.category_id
        WHERE category.is_active AND {condition} ORDER BY category.id LIMIT 1
        """);

    /// <summary>A fan with a fixed price and stock: a product of a stock-tracked category (SF_P, 0015).</summary>
    protected async Task<Dictionary<string, object?>> FanAsync(Guid branchId, string name = "Havells ceiling fan",
        string? brand = "Havells", string? model = "Festiva 1200") => new()
        {
            ["branchId"] = branchId,
            ["newItem"] = new Dictionary<string, object?>
            {
                ["categoryId"] = await CategoryAsync("fans"), ["kind"] = "PRODUCT", ["name"] = name, ["brand"] = brand,
                ["model"] = model
            },
            ["priceType"] = "FIXED",
            ["priceAmount"] = 2499,
            ["stockStatus"] = "IN_STOCK"
        };

    /// <summary>
    /// A dance class: a service of the Classes &amp; learning cluster, which takes batches (owner Q9).
    /// </summary>
    protected async Task<Dictionary<string, object?>> DanceClassAsync(Guid branchId, string name = "Bharatanatyam") =>
        new()
        {
            ["branchId"] = branchId,
            ["newItem"] = new Dictionary<string, object?>
            {
                ["categoryId"] = await CategoryAsync("dance-classes"), ["kind"] = "SERVICE", ["name"] = name
            },
            ["priceType"] = "FIXED",
            ["priceAmount"] = 1500,
            ["priceUnit"] = "month",
            ["priceUnitKn"] = "ತಿಂಗಳು"
        };

    private protected static Task<HttpResponseMessage> CreateAsync(ProviderApiTestHost host, string token,
        object body) => host.PostAsync(Offers, token, body);

    private protected static async Task<JsonElement> CreatedOfferAsync(ProviderApiTestHost host, string token,
        object body) => await CreatedAsync(await CreateAsync(host, token, body));

    private protected static Task<HttpResponseMessage> GetAsync(ProviderApiTestHost host, string token, Guid offerId) =>
        host.SendAsync(HttpMethod.Get, $"{Offers}/{offerId}", token);

    private protected static async Task<JsonElement> OfferAsync(ProviderApiTestHost host, string token, Guid offerId)
    {
        var response = await GetAsync(host, token, offerId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>A PATCH at the version the offer was read (If-Match), unless a version is given.</summary>
    private protected static Task<HttpResponseMessage> PatchOfferAsync(ProviderApiTestHost host, string token,
        JsonElement offer, object body, int? version = null) =>
        host.SendAsync(HttpMethod.Patch, $"{Offers}/{offer.GetProperty("id").GetGuid()}", token, body,
            new Dictionary<string, string>
            {
                ["If-Match"] = $"\"{version ?? offer.GetProperty("version").GetInt32()}\""
            });

    private protected static async Task<JsonElement> PatchedOfferAsync(ProviderApiTestHost host, string token,
        JsonElement offer, object body)
    {
        var response = await PatchOfferAsync(host, token, offer, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>API-50.8 at the version the offer was read (If-Match), unless one is given; none when null.</summary>
    private protected static Task<HttpResponseMessage> TransitionAsync(ProviderApiTestHost host, string token,
        JsonElement offer, string action, int? version = null, bool sendsVersion = true)
    {
        var offerId = offer.GetProperty("id").GetGuid();
        var (method, path) = action == "delete"
            ? (HttpMethod.Delete, $"{Offers}/{offerId}")
            : (HttpMethod.Post, $"{Offers}/{offerId}/{action}");
        return host.SendAsync(method, path, token, null, sendsVersion
            ? new Dictionary<string, string>
            {
                ["If-Match"] = $"\"{version ?? offer.GetProperty("version").GetInt32()}\""
            }
            : null);
    }

    /// <summary>A transition that must succeed with the offer in its answer.</summary>
    private protected static async Task<JsonElement> TransitionedAsync(ProviderApiTestHost host, string token,
        JsonElement offer, string action)
    {
        var response = await TransitionAsync(host, token, offer, action);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>API-50.6 with a fresh Idempotency-Key unless one is given, and If-Match only when given.</summary>
    private protected static Task<HttpResponseMessage> ConfirmAsync(ProviderApiTestHost host, string token,
        Guid offerId, object body, string? key = null, string? ifMatch = null)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Guid.NewGuid().ToString() };
        if (ifMatch is not null) headers["If-Match"] = ifMatch;
        return host.SendAsync(HttpMethod.Post, $"{Offers}/{offerId}/confirm", token, body, headers);
    }

    /// <summary>
    /// API-50.11 with a fresh Idempotency-Key unless one is given; none when <paramref name="key"/> is "".
    /// </summary>
    private protected static Task<HttpResponseMessage> CopyOffersAsync(ProviderApiTestHost host, string token,
        object body, string? key = null) =>
        host.SendAsync(HttpMethod.Post, $"{Offers}/copy", token, body, key == ""
            ? null
            : new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Guid.NewGuid().ToString() });

    private protected static object CopyBody(Guid fromBranchId, Guid toBranchId, params Guid[] offerIds) =>
        new { fromBranchId, toBranchId, offerIds };

    /// <summary>
    /// The OfferingChanged events of an offer, oldest first: status, changed fields (joined by commas), version.
    /// </summary>
    protected async Task<List<(string Status, string Fields, int Version)>> OfferEventsAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var payloads = await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = 'OfferingChanged' AND aggregate_id = @offerId ORDER BY id
            """, new { offerId });
        return payloads.Select(payload =>
        {
            var root = JsonDocument.Parse(payload).RootElement;
            return (root.GetProperty("status").GetString()!,
                string.Join(",", root.GetProperty("changedFields").EnumerateArray().Select(field => field.GetString())),
                root.GetProperty("sourceVersion").GetInt32());
        }).ToList();
    }

    /// <summary>The field codes of a problem's <c>errors[]</c>, by field.</summary>
    protected static async Task<Dictionary<string, string>> FieldErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("errors").EnumerateArray()
            .ToDictionary(error => error.GetProperty("field").GetString()!, error => error.GetProperty("code")
                .GetString()!);
    }

    protected async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    protected async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }
}
