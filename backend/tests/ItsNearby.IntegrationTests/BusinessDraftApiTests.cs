using System.Net;
using System.Net.Http.Json;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 1: draft businesses and the duplicate check (API-40.1–40.4, PROV-01.1, DEC-032, security review
/// ST-050 S-3/S-4/S-9). The seeded "Sharma Plumbing" (ST-040) is published with the public phone +919876543210.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessDraftApiTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task A_draft_is_created_and_only_its_creator_can_read_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var stranger = await host.SignInAsync();

        var created = await host.PostAsync("/v1/provider/businesses", creator, new
        {
            displayName = "  Meera Tailoring Works ",
            primaryCategoryId = Plumbing,
            description = "Blouses in a day."
        });
        var draft = await ProviderApiTestHost.JsonAsync(created);
        var id = draft.GetProperty("id").GetString();
        var mine = await host.SendAsync(HttpMethod.Get, $"/v1/provider/businesses/{id}", creator);
        var theirs = await host.SendAsync(HttpMethod.Get, $"/v1/provider/businesses/{id}", stranger);
        var list = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, "/v1/provider/businesses", creator));
        var publicProfile = await host.Auth.Client.GetAsync($"/v1/businesses/{id}");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("Meera Tailoring Works", draft.GetProperty("displayName").GetString());
        Assert.Equal("DRAFT", draft.GetProperty("publicationStatus").GetString());
        Assert.Equal("UNVERIFIED", draft.GetProperty("verificationStatus").GetString());
        Assert.Equal("NEVER_MANAGED", draft.GetProperty("managementStatus").GetString());
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Equal("\"1\"", mine.Headers.ETag?.Tag);
        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Equal(id, list.GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Equal("DRAFT_CREATOR", list.GetProperty("items")[0].GetProperty("roles")[0].GetString());
        Assert.Equal(HttpStatusCode.NotFound, publicProfile.StatusCode); // S-9: a draft is never public
    }

    [Fact]
    public async Task A_guest_cannot_create_a_business()
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.Auth.Client.PostAsJsonAsync("/v1/provider/businesses",
            new { displayName = "Meera Tailoring Works", primaryCategoryId = Plumbing });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("98765 43210")]
    [InlineData("+91 98765-43210")]
    [InlineData("0 9876543210")]
    [InlineData("೯೮೭೬೫೪೩೨೧೦")]
    [InlineData("９８７６５４３２１０")]
    public async Task The_duplicate_check_finds_a_business_by_any_spelling_of_its_phone_and_tells_nothing_more(
        string phone)
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();

        var response = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check", caller,
            new { name = "Totally Different Name", phone, categoryId = Plumbing });

        var body = await response.Content.ReadAsStringAsync();
        var candidate = (await ProviderApiTestHost.JsonAsync(response)).GetProperty("candidates")[0];
        Assert.Equal(MainBusiness, candidate.GetProperty("businessId").GetString());
        Assert.Equal("HIGH", candidate.GetProperty("matchScore").GetString());
        Assert.False(candidate.GetProperty("claimable").GetBoolean()); // VERIFIED: a transfer, not a claim
        Assert.All(ContactValues, value => Assert.DoesNotContain(value, body));
        Assert.DoesNotContain("80 Feet Road", body);
        Assert.DoesNotContain("phone", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_duplicate_check_finds_a_similar_name_only_near_the_given_point()
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();

        var near = await CheckAsync(host, caller, new { name = "Sharma Plumbing Works", lat = 12.9353, lon = 77.6246 });
        var far = await CheckAsync(host, caller, new { name = "Sharma Plumbing Works", lat = 13.05, lon = 77.6 });

        Assert.Equal(MainBusiness, near.GetProperty("candidates")[0].GetProperty("businessId").GetString());
        Assert.Equal(0, far.GetProperty("candidates").GetArrayLength());
    }

    [Fact]
    public async Task A_name_like_an_existing_business_needs_an_acknowledgement_which_is_kept()
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();

        var warned = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing });
        var created = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing, acknowledgeDuplicates = true });

        Assert.Equal(HttpStatusCode.Conflict, warned.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(warned);
        Assert.Equal("duplicate_business_suspected", problem.GetProperty("code").GetString());
        Assert.Equal(MainBusiness, problem.GetProperty("candidates")[0].GetProperty("businessId").GetString());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.NotNull(await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(connection,
            "SELECT duplicate_acknowledged_at FROM provider.businesses WHERE id = @id", new { id }));
    }

    [Theory]
    [InlineData("displayName", "Meera Tailors 98450 12345")]
    [InlineData("displayName", "Meera Tailors ೯೮೪೫೦೧೨೩೪೫")]
    [InlineData("displayName", "Meera Tailors ９８４５０１２３４５")]
    [InlineData("description", "Write to meera.tailors@gmail.com")]
    [InlineData("description", "Write to meera at gmail dot com")]
    [InlineData("description", "Blouses.\nCall 080-2345-6789 now")]
    [InlineData("legalName", "Meera (98450) 12345")]
    public async Task Contact_details_in_public_text_are_refused(string field, string text)
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();
        var body = new Dictionary<string, object?>
        {
            ["displayName"] = "Meera Tailoring Works",
            ["primaryCategoryId"] = Plumbing,
            ["acknowledgeDuplicates"] = true,
            [field] = text
        };

        var response = await host.PostAsync("/v1/provider/businesses", caller, body);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("contact_details_not_allowed", await AuthTestHost.ErrorCodeOf(response));
    }

    [Theory]
    [InlineData("https://wa.me/919845012345", HttpStatusCode.UnprocessableEntity)]
    [InlineData("https://api.whatsapp.com/send?phone=919845012345", HttpStatusCode.UnprocessableEntity)]
    [InlineData("tel:+919845012345", HttpStatusCode.BadRequest)]
    [InlineData("https://meera .example", HttpStatusCode.BadRequest)]
    public async Task A_website_that_is_a_phone_or_not_https_is_refused(string website, HttpStatusCode expected)
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();

        var response = await host.PostAsync("/v1/provider/businesses", caller, new
        {
            displayName = "Meera Tailoring Works",
            primaryCategoryId = Plumbing,
            website,
            acknowledgeDuplicates = true
        });

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task A_draft_is_changed_only_at_the_version_read()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var id = await host.CreateDraftAsync(creator);
        var path = $"/v1/provider/businesses/{id}";
        var change = new { description = "Blouses in a day." };

        var withoutVersion = await host.SendAsync(HttpMethod.Patch, path, creator, change);
        var changed = await host.SendAsync(HttpMethod.Patch, path, creator, change, IfMatch("1"));
        var stale = await host.SendAsync(HttpMethod.Patch, path, creator, change, IfMatch("1"));
        var byStranger = await host.SendAsync(HttpMethod.Patch, path, await host.SignInAsync(), change, IfMatch("2"));

        Assert.Equal(HttpStatusCode.PreconditionRequired, withoutVersion.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var draft = await ProviderApiTestHost.JsonAsync(changed);
        Assert.Equal("Blouses in a day.", draft.GetProperty("description").GetString());
        Assert.Equal("Meera Tailoring Works", draft.GetProperty("displayName").GetString());
        Assert.Equal(2, draft.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
    }

    [Fact]
    public async Task A_new_primary_category_replaces_the_old_one_when_no_list_is_sent()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var id = await host.CreateDraftAsync(creator);
        var other = await CategoryOtherThanPlumbingAsync(host);

        var changed = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{id}", creator,
            new { primaryCategoryId = other }, IfMatch("1"));

        var draft = await ProviderApiTestHost.JsonAsync(changed);
        Assert.Equal(other, draft.GetProperty("primaryCategoryId").GetString());
        Assert.Equal([other],
            draft.GetProperty("categoryIds").EnumerateArray().Select(item => item.GetString()));
    }

    [Fact]
    public async Task A_change_to_the_categories_alone_raises_the_business_version()
    {
        // ST-051 slice 4b (0054, design §21): a branch's search document is rewritten only when its branch's or its
        // business's version grows, and the business's categories live in another table.
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var id = await host.CreateDraftAsync(creator);
        var other = await CategoryOtherThanPlumbingAsync(host);

        var changed = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{id}", creator,
            new { categoryIds = new[] { Plumbing, other } }, IfMatch("1"));

        var draft = await ProviderApiTestHost.JsonAsync(changed);
        Assert.Equal([Plumbing, other],
            draft.GetProperty("categoryIds").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal(2, draft.GetProperty("version").GetInt32());
    }

    public static TheoryData<object> BadDuplicateChecks => new()
    {
        new { name = "M" },
        new { name = (string?)null },
        new { name = new string('a', 121) },
        new { name = "Meera Tailoring Works", lat = 12.9 },
        new { name = "Meera Tailoring Works", lon = 77.6 },
        new { name = "Meera Tailoring Works", lat = -100.0, lon = 77.6 },
        new { name = "Meera Tailoring Works", lat = 12.9, lon = 200.0 },
        new { name = "Meera Tailoring Works", lat = 12.9, lon = -200.0 },
        new { name = "Meera Tailoring Works", lat = 120.0, lon = 77.6 },
        new { name = "Meera Tailoring Works", phone = "12345" }
    };

    [Theory]
    [MemberData(nameof(BadDuplicateChecks))]
    public async Task A_bad_duplicate_check_is_refused(object body)
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check",
            await host.SignInAsync(), body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(null, Plumbing)]
    [InlineData("Meera Tailoring Works", null)]
    public async Task A_business_needs_a_name_and_a_primary_category(string? displayName, string? primaryCategoryId)
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.PostAsync("/v1/provider/businesses", await host.SignInAsync(),
            new { displayName, primaryCategoryId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_name_in_kannada_only_gets_a_slug_and_a_draft()
    {
        await using var host = new ProviderApiTestHost(database);

        var id = await host.CreateDraftAsync(await host.SignInAsync(), "ಮೀರಾ ಟೈಲರ್ಸ್");

        await using var connection = await database.DataSource.OpenConnectionAsync();
        var slug = await Dapper.SqlMapper.ExecuteScalarAsync<string>(connection,
            "SELECT slug::text FROM provider.businesses WHERE id = @id", new { id = Guid.Parse(id) });
        Assert.StartsWith("business-", slug);
    }

    [Fact]
    public async Task Every_field_of_a_draft_can_be_changed_at_once()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var id = await host.CreateDraftAsync(creator);

        var changed = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{id}", creator, new
        {
            displayName = "Meera Tailors", displayNameKn = "ಮೀರಾ ಟೈಲರ್ಸ್", legalName = "Meera Devi",
            primaryCategoryId = Plumbing, categoryIds = new[] { Plumbing }, description = "Blouses.",
            website = "https://meera.example"
        }, IfMatch("1"));
        var refused = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{id}", creator,
            new { displayName = "M" }, IfMatch("2"));
        var badVersion = await host.SendAsync(HttpMethod.Patch, $"/v1/provider/businesses/{id}", creator,
            new { displayName = "Meera" }, IfMatch("0"));

        var draft = await ProviderApiTestHost.JsonAsync(changed);
        Assert.Equal("ಮೀರಾ ಟೈಲರ್ಸ್", draft.GetProperty("displayNameKn").GetString());
        Assert.Equal("Meera Devi", draft.GetProperty("legalName").GetString());
        Assert.Equal("https://meera.example", draft.GetProperty("website").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, badVersion.StatusCode);
    }

    [Fact]
    public async Task The_duplicate_check_is_limited_per_user()
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();
        var statuses = new List<HttpStatusCode>();

        for (var check = 0; check <= 30; check++)
            statuses.Add((await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check", caller,
                new { name = "Meera Tailoring Works" })).StatusCode);
        var otherUser = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check",
            await host.SignInAsync(), new { name = "Meera Tailoring Works" });

        Assert.All(statuses.Take(30), status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[30]);
        Assert.Equal(HttpStatusCode.OK, otherUser.StatusCode);
    }

    private static async Task<System.Text.Json.JsonElement> CheckAsync(ProviderApiTestHost host, string caller,
        object body) =>
        await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Post,
            "/v1/provider/businesses/duplicate-check", caller, body));

    private static async Task<string> CategoryOtherThanPlumbingAsync(ProviderApiTestHost host)
    {
        var categories = await ProviderApiTestHost.JsonAsync(await host.Auth.Client.GetAsync("/v1/categories"));
        return categories.GetProperty("items").EnumerateArray()
            .Select(category => category.GetProperty("id").GetString()!)
            .First(categoryId => categoryId != Plumbing);
    }

    private static Dictionary<string, string> IfMatch(string version) => new() { ["If-Match"] = $"\"{version}\"" };
}
