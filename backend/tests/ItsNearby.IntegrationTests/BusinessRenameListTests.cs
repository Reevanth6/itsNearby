using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0b: the staff list of waiting renames and one item of it (design §21.3, §22.2, §22.3, §24; DEC-056).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessRenameListTests(PostgresFixture database) : BusinessRenameTestBase(database)
{
    [Fact]
    public async Task Only_staff_with_a_verified_factor_reach_the_list_the_item_and_the_decision()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var steps = new VerificationSteps(host, Database);
        var customer = await host.SignInAsync();
        var unverified = await steps.StaffAsync(isVerified: false);
        (HttpMethod Method, string Path)[] routes =
        [
            (HttpMethod.Get, Renames),
            (HttpMethod.Get, RenamePath(waiting.BusinessId)),
            (HttpMethod.Post, $"{RenamePath(waiting.BusinessId)}/decision")
        ];

        foreach (var (method, path) in routes)
        {
            var body = method == HttpMethod.Post ? Approve(waiting.RequestedAt) : null;
            var headers = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
            Assert.True(HttpStatusCode.Unauthorized ==
                (await host.Auth.SendSignedInAsync(method, path, null, body, headers)).StatusCode, $"guest: {path}");
            foreach (var (who, token) in new[]
                     {
                         ("customer", customer), ("unverified staff", unverified.Token),
                         ("the owner", waiting.Ready.Owner.Token)
                     })
                Assert.True(HttpStatusCode.Forbidden ==
                    (await host.SendAsync(method, path, token, body, headers)).StatusCode, $"{who}: {path}");
        }

        Assert.Equal(NewName, (await NamesAsync(waiting.BusinessId)).PendingDisplayName);
    }

    [Fact]
    public async Task A_waiting_rename_shows_public_facts_only_and_the_item_matches_the_list()
    {
        // Security §22.2: the names, the categories and the shops' localities; never who asked or the legal name.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var waiting = await WaitingRenameAsync(host, branchOf: businessId => Storefront(businessId, Gps(AtTheShop)));
        await ExecuteAsync("UPDATE provider.businesses SET legal_name = 'Meera Legal Pvt Ltd' WHERE id = @id",
            waiting.BusinessId);
        // A draft shop in another locality is not public, so its locality isn't named.
        var draftId = await StorefrontOfAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, "Meera East");
        await ExecuteAsync("""
            UPDATE provider.branches
            SET locality_id = (SELECT id FROM taxonomy.localities WHERE name_en <> 'Koramangala' ORDER BY slug LIMIT 1)
            WHERE id = @id
            """, draftId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await host.SendAsync(HttpMethod.Get, Renames, moderator.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var item = ItemOf(await AllItemsAsync(host, moderator.Token), waiting.BusinessId);
        Assert.Equal(
            ["branchCount", "businessId", "categories", "current", "localities", "pending", "previous", "requestedAt",
                "verificationStatus"],
            item.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal((waiting.PublicName, NewName, NewNameKn, waiting.RequestedAt, "VERIFIED", 2),
            (item.GetProperty("current").GetProperty("displayName").GetString(),
                item.GetProperty("pending").GetProperty("displayName").GetString(),
                item.GetProperty("pending").GetProperty("displayNameKn").GetString(),
                item.GetProperty("requestedAt").GetDateTimeOffset(),
                item.GetProperty("verificationStatus").GetString(), item.GetProperty("branchCount").GetInt32()));
        Assert.Equal([await CategoryNameAsync()], Strings(item.GetProperty("categories")));
        Assert.Equal(["Koramangala"], Strings(item.GetProperty("localities")));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("previous").ValueKind);
        var text = item.GetRawText();
        Assert.DoesNotContain("Meera Legal", text);
        Assert.DoesNotContain(waiting.Ready.Owner.UserId.ToString(), text);
        var single = await OkAsync(await ReadRenameAsync(host, moderator.Token, waiting.BusinessId));
        Assert.Equal(text, single.GetRawText());
    }

    [Fact]
    public async Task A_service_provider_s_rename_names_no_locality()
    {
        // LOC-05: a service-area-only branch's locality is not a public fact.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var item = await OkAsync(await ReadRenameAsync(host, moderator.Token, waiting.BusinessId));

        Assert.Empty(Strings(item.GetProperty("localities")));
    }

    [Fact]
    public async Task Only_a_verified_business_s_waiting_rename_is_listed()
    {
        // Architect §22.1 A1: REVOKED and archived businesses, and a withdrawn rename, are left out.
        await using var host = Host();
        var revoked = await WaitingRenameAsync(host, isPublished: false);
        var archived = await WaitingRenameAsync(host, isPublished: false);
        var withdrawn = await WaitingRenameAsync(host, isPublished: false);
        var listed = await WaitingRenameAsync(host, isPublished: false);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id",
            revoked.BusinessId);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", archived.BusinessId);
        await ExecuteAsync("""
            UPDATE provider.businesses
            SET pending_display_name = NULL, pending_display_name_kn = NULL, name_review_since = NULL,
                name_review_requested_by = NULL
            WHERE id = @id
            """, withdrawn.BusinessId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var ids = (await AllItemsAsync(host, moderator.Token)).Select(item => item.GetProperty("businessId").GetGuid())
            .ToList();

        Assert.Contains(listed.BusinessId, ids);
        foreach (var left in new[] { revoked, archived, withdrawn })
        {
            Assert.DoesNotContain(left.BusinessId, ids);
            await AssertProblemAsync(await ReadRenameAsync(host, moderator.Token, left.BusinessId),
                HttpStatusCode.NotFound, "not_found");
        }
        await AssertProblemAsync(await ReadRenameAsync(host, moderator.Token, Guid.NewGuid()),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_page_holds_fifty_oldest_request_first_and_the_cursor_brings_the_rest()
    {
        // Architect §22.1 A4: keyset on (requestedAt, businessId); the 51 asked for in 2000 come before every other.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var clones = (await connection.QueryAsync<Guid>("""
            INSERT INTO provider.businesses
            SELECT (jsonb_populate_record(NULL::provider.businesses, to_jsonb(business) || jsonb_build_object(
              'id', gen_random_uuid(), 'slug', business.slug || '-clone-' || n,
              'name_review_since', timestamptz '2000-01-01' + make_interval(mins => n)))).*
            FROM provider.businesses business, generate_series(1, 51) n
            WHERE business.id = @businessId
            RETURNING id
            """, new { businessId = waiting.BusinessId })).ToHashSet();
        try
        {
            var first = await OkAsync(await host.SendAsync(HttpMethod.Get, Renames, moderator.Token));
            var firstItems = first.GetProperty("items").EnumerateArray().ToList();
            Assert.Equal(50, firstItems.Count);
            Assert.All(firstItems, item => Assert.Contains(item.GetProperty("businessId").GetGuid(), clones));
            var requested = firstItems.Select(item => item.GetProperty("requestedAt").GetDateTimeOffset()).ToList();
            Assert.Equal(requested.Order(), requested);
            var cursor = first.GetProperty("nextCursor").GetString();
            var second = await OkAsync(await host.SendAsync(HttpMethod.Get,
                $"{Renames}?cursor={Uri.EscapeDataString(cursor!)}", moderator.Token));
            var rest = second.GetProperty("items")[0].GetProperty("businessId").GetGuid();
            Assert.Contains(rest, clones);
            Assert.Equal(51, firstItems.Select(item => item.GetProperty("businessId").GetGuid()).Append(rest)
                .Distinct().Count());
            foreach (var bad in new[] { "nope", "1_2", $"{long.MaxValue}_{Guid.NewGuid()}" })
                await AssertProblemAsync(await host.SendAsync(HttpMethod.Get,
                    $"{Renames}?cursor={Uri.EscapeDataString(bad)}", moderator.Token),
                    HttpStatusCode.BadRequest, "invalid_cursor");
        }
        finally
        {
            await connection.ExecuteAsync("DELETE FROM provider.businesses WHERE id = ANY(@ids)",
                new { ids = clones.ToArray() });
        }
    }

    private async Task<string> CategoryNameAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<string>("""
            SELECT name FROM taxonomy.category_translations WHERE category_id = @id::uuid AND locale = 'en'
            """, new { id = ProfileSeed.Plumbing });
    }

    private static JsonElement ItemOf(IEnumerable<JsonElement> items, Guid businessId) =>
        Assert.Single(items, item => item.GetProperty("businessId").GetGuid() == businessId);

    /// <summary>Every item of the staff list, page by page.</summary>
    private static async Task<List<JsonElement>> AllItemsAsync(ProviderApiTestHost host, string token)
    {
        var items = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var path = cursor is null ? Renames : $"{Renames}?cursor={Uri.EscapeDataString(cursor)}";
            var page = await OkAsync(await host.SendAsync(HttpMethod.Get, path, token));
            items.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        return items;
    }
}
