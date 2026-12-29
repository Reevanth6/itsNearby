using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-121 (design §5): the staff list of links that wait, and one of it.</summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessWebsiteListTests(PostgresFixture database) : BusinessWebsiteTestBase(database)
{
    [Fact]
    public async Task Only_staff_with_a_verified_factor_reach_any_of_it()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var customer = await host.SignInAsync();
        var unverified = await new VerificationSteps(host, Database).StaffAsync(isVerified: false);
        (HttpMethod Method, string Path, object? Body)[] routes =
        [
            (HttpMethod.Get, Websites, null),
            (HttpMethod.Get, WebsitePath(waiting.BusinessId), null),
            (HttpMethod.Post, $"{WebsitePath(waiting.BusinessId)}/decision", Approve(Link, waiting.RequestedAt)),
            (HttpMethod.Post, $"{WebsitePath(waiting.BusinessId)}/removal", Removal(Link))
        ];

        foreach (var (method, path, body) in routes)
        {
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

        Assert.Null((await WebsiteAsync(waiting.BusinessId)).Approved);
    }

    [Fact]
    public async Task A_waiting_link_shows_both_links_their_hosts_and_public_facts_only()
    {
        // Security ST-053 S-12: never who asked or the legal name.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var first = await WaitingWebsiteAsync(host, branchOf: businessId => Storefront(businessId, Gps(AtTheShop)));
        await DecidedAsync(await DecideAsync(host, moderator.Token, first.BusinessId,
            Approve(Link, first.RequestedAt)));
        // Its second letter a is Cyrillic: only the host's ASCII form tells it from another shop's.
        var waiting = await AskAsync(host, first.Ready, "https://shаrma.example.in/");
        await ExecuteAsync("UPDATE provider.businesses SET legal_name = 'Meera Legal Pvt Ltd' WHERE id = @id",
            waiting.BusinessId);

        var response = await host.SendAsync(HttpMethod.Get, Websites, moderator.Token);

        Assert.True(response.Headers.CacheControl?.NoStore);
        var item = ItemOf(await AllStaffItemsAsync(host, moderator.Token, Websites), waiting.BusinessId);
        Assert.Equal(
            ["branchCount", "businessId", "categories", "current", "displayName", "displayNameKn", "localities",
                "operationalStatus", "pending", "requestedAt", "verificationStatus"], NamesOf(item));
        Assert.Equal((Link, "meera.example.in"), LinkOf(item.GetProperty("current")));
        Assert.Equal(("https://shаrma.example.in/", "xn--shrma-5ve.example.in"), LinkOf(item.GetProperty("pending")));
        Assert.Equal((waiting.RequestedAt, "VERIFIED", "ACTIVE", 1),
            (item.GetProperty("requestedAt").GetDateTimeOffset(), item.GetProperty("verificationStatus").GetString(),
                item.GetProperty("operationalStatus").GetString(), item.GetProperty("branchCount").GetInt32()));
        Assert.Equal([await PlumbingNameAsync()], Strings(item.GetProperty("categories")));
        Assert.Equal(["Koramangala"], Strings(item.GetProperty("localities")));
        var text = item.GetRawText();
        Assert.DoesNotContain("Meera Legal", text);
        Assert.DoesNotContain(waiting.Ready.Owner.UserId.ToString(), text);
        var single = await OkAsync(await ReadWebsiteAsync(host, moderator.Token, waiting.BusinessId));
        Assert.Equal(text, single.GetRawText());
    }

    [Fact]
    public async Task A_link_waits_while_its_business_is_verified_and_a_suspended_one_is_listed_with_its_state()
    {
        // Design §2: worked out from the row; nobody has to start a review.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var suspended = await WaitingWebsiteAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE',
              suspension_reason = 'FRAUD' WHERE id = @id
            """, suspended.BusinessId);
        var other = await ReadyBranchAsync(host);

        await AssertNotWaitingAsync(host, moderator, other.BusinessId); // it has no link
        var waiting = await AskAsync(host, other, Link);
        foreach (var (state, back) in new[]
                 {
                     ("verification_status = 'UNVERIFIED'", "verification_status = 'VERIFIED'"),
                     ("verification_status = 'REVOKED'", "verification_status = 'VERIFIED'"),
                     ("archived_at = now()", "archived_at = NULL")
                 })
        {
            await ExecuteAsync($"UPDATE provider.businesses SET {state} WHERE id = @id", other.BusinessId);
            await AssertNotWaitingAsync(host, moderator, other.BusinessId);
            await ExecuteAsync($"UPDATE provider.businesses SET {back} WHERE id = @id", other.BusinessId);
        }

        await DecidedAsync(await DecideAsync(host, moderator.Token, other.BusinessId,
            Approve(Link, waiting.RequestedAt)));
        await AssertNotWaitingAsync(host, moderator, other.BusinessId);
        await AssertNotWaitingAsync(host, moderator, Guid.NewGuid());
        var listed = ItemOf(await AllStaffItemsAsync(host, moderator.Token, Websites), suspended.BusinessId);
        Assert.Equal(("SUSPENDED", JsonValueKind.Null), (listed.GetProperty("operationalStatus").GetString(),
            listed.GetProperty("current").ValueKind));
        Assert.Empty(Strings(listed.GetProperty("localities"))); // LOC-05: a service provider's isn't public
    }

    [Fact]
    public async Task A_draft_s_link_waits_from_the_day_its_business_is_verified()
    {
        // DEC-107 item 4, design §2: no review starts while the draft is private.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var creator = await host.SignInAsUserAsync();
        var businessId = Guid.Parse(await host.CreateDraftAsync(creator.Token));
        await PatchOkAsync(host, creator.Token, businessId, new { website = Link });
        var asDraft = await ReadWebsiteAsync(host, moderator.Token, businessId);

        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            businessId);
        var verified = await OkAsync(await ReadWebsiteAsync(host, moderator.Token, businessId));
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", businessId);

        Assert.Equal(HttpStatusCode.NotFound, asDraft.StatusCode);
        Assert.Equal((Link, "meera.example.in"), LinkOf(verified.GetProperty("pending")));
    }

    [Fact]
    public async Task A_page_holds_fifty_oldest_first_and_the_cursor_brings_the_rest()
    {
        // The 51 asked for in 2000 come before every other; half have no time of their own but their business's.
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var clones = (await connection.QueryAsync<Guid>("""
            INSERT INTO provider.businesses
            SELECT (jsonb_populate_record(NULL::provider.businesses, to_jsonb(business) || jsonb_build_object(
              'id', gen_random_uuid(), 'slug', business.slug || '-clone-' || n,
              'created_at', timestamptz '2000-01-01' + make_interval(mins => n),
              'website_asked_at', CASE WHEN n % 2 = 0 THEN timestamptz '2000-01-01' + make_interval(mins => n) END
              ))).*
            FROM provider.businesses business, generate_series(1, 51) n
            WHERE business.id = @businessId
            RETURNING id
            """, new { businessId = waiting.BusinessId })).ToHashSet();
        try
        {
            var first = await OkAsync(await host.SendAsync(HttpMethod.Get, Websites, moderator.Token));
            var firstItems = first.GetProperty("items").EnumerateArray().ToList();
            Assert.Equal(50, firstItems.Count);
            Assert.All(firstItems, item => Assert.Contains(item.GetProperty("businessId").GetGuid(), clones));
            var requested = firstItems.Select(item => item.GetProperty("requestedAt").GetDateTimeOffset()).ToList();
            Assert.Equal(requested.Order(), requested);
            var cursor = first.GetProperty("nextCursor").GetString();
            var second = await OkAsync(await host.SendAsync(HttpMethod.Get,
                $"{Websites}?cursor={Uri.EscapeDataString(cursor!)}", moderator.Token));
            var rest = second.GetProperty("items")[0].GetProperty("businessId").GetGuid();
            Assert.Contains(rest, clones);
            Assert.DoesNotContain(rest, firstItems.Select(item => item.GetProperty("businessId").GetGuid()));
            await AssertProblemAsync(await host.SendAsync(HttpMethod.Get, $"{Websites}?cursor=nope",
                moderator.Token), HttpStatusCode.BadRequest, "invalid_cursor");
        }
        finally
        {
            await connection.ExecuteAsync("DELETE FROM provider.businesses WHERE id = ANY(@ids)",
                new { ids = clones.ToArray() });
        }
    }

    [Fact]
    public async Task The_list_reads_the_index_made_for_it()
    {
        // 0086: the planner takes a partial index only while the query's condition implies the index's, so this fails
        // when WaitsSql or RequestedAtSql and the migration part.
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("SET LOCAL enable_seqscan = off; SET LOCAL enable_sort = off", null, transaction);

        var plan = string.Join('\n', await connection.QueryAsync<string>($"""
            EXPLAIN SELECT business.id FROM provider.businesses business WHERE {BusinessWebsites.WaitsSql}
            ORDER BY {BusinessWebsites.RequestedAtSql}, business.id LIMIT 51
            """, null, transaction));

        Assert.Contains("ix_business_website_review", plan);
        Assert.DoesNotContain("Sort", plan);
    }

    private static async Task AssertNotWaitingAsync(ProviderApiTestHost host, StaffMember staff, Guid businessId)
    {
        Assert.DoesNotContain(await AllStaffItemsAsync(host, staff.Token, Websites),
            item => item.GetProperty("businessId").GetGuid() == businessId);
        await AssertProblemAsync(await ReadWebsiteAsync(host, staff.Token, businessId), HttpStatusCode.NotFound,
            "not_found");
    }

    private static (string?, string?) LinkOf(JsonElement link) =>
        (link.GetProperty("url").GetString(), link.GetProperty("host").GetString());
}
