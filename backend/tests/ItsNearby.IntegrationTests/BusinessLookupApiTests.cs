using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 2 (design §2, §3; SCR-AD-13): staff find a business by name or id, suspended and archived ones too, and
/// read its page: people masked, every branch, and why it was suspended.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessLookupApiTests(PostgresFixture database) : ProviderDashboardWriteTestBase(database)
{
    private const string Businesses = "/v1/admin/businesses";

    [Fact]
    public async Task A_business_is_found_by_part_of_its_name_a_misspelling_or_its_id()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await NamedAsync(host, "Zebrafinch Tailoring_100% Cotton");
        await ExecuteAsync(Suspensions.OfBusiness, ready.BusinessId);

        foreach (var typed in new[] { "brafinch", "Zebrafinch Tailorin", "ing_100% c", ready.BusinessId.ToString() })
        {
            var found = Assert.Single(await FindAsync(host, moderator.Token, typed));
            Assert.Equal((ready.BusinessId, "Koramangala", "SUSPENDED", false), (found.GetProperty("id").GetGuid(),
                found.GetProperty("localityName").GetString(),
                found.GetProperty("statuses").GetProperty("operational").GetString(),
                found.GetProperty("statuses").GetProperty("isArchived").GetBoolean()));
        }
        // The wildcards are text: "_" and "%" match only themselves.
        Assert.Empty(await FindAsync(host, moderator.Token, "ing%c%n"));
        Assert.Empty(await FindAsync(host, moderator.Token, Guid.NewGuid().ToString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?q=ab")]
    [InlineData("?q=98765%2043210")]
    [InlineData("?q=%2B919876543210")]
    public async Task A_short_text_or_a_phone_number_is_refused(string query)
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await host.SendAsync(HttpMethod.Get, Businesses + query, moderator.Token);

        Assert.Equal("q", Assert.Single(await FieldErrorsAsync(response)).Field);
    }

    [Fact]
    public async Task The_page_shows_the_people_the_branches_and_why_it_was_suspended()
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await PublishedBranchAsync(host);
        var archivedId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Old shop");
        await ExecuteAsync("""
            UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now(), locality_id = NULL WHERE id = @id
            """, archivedId);
        await ExecuteAsync("""
            UPDATE provider.branches SET location_review_reason = 'CHANGE_LIMIT', location_review_since = now()
            WHERE id = @id
            """, archivedId);
        await ExecuteAsync("""
            UPDATE provider.businesses SET previous_display_name = 'Meera Stores', previous_name_replaced_at = now()
            WHERE id = @id
            """, ready.BusinessId);
        await OkAsync(await steps.ChangeAsync(await steps.AdminAsync(), "businesses", ready.BusinessId, "suspend",
            "FRAUD"));

        var page = await OkJsonAsync(host, moderator.Token, $"{Businesses}/{ready.BusinessId}");

        Assert.Equal(("SUSPENDED", "FRAUD", "Meera Stores", false, await BusinessVersionAsync(ready.BusinessId)),
            (page.GetProperty("statuses").GetProperty("operational").GetString(),
                page.GetProperty("suspension").GetProperty("reasonCode").GetString(),
                page.GetProperty("previousNames").GetProperty("displayName").GetString(),
                page.GetProperty("hasRenameWaiting").GetBoolean(), page.GetProperty("version").GetInt32()));
        var people = page.GetProperty("people").EnumerateArray().ToList();
        Assert.Equal([(true, false), (false, true)], people.Select(person =>
            (person.GetProperty("isOwner").GetBoolean(), person.GetProperty("isCreator").GetBoolean())));
        Assert.All(people, person => Assert.StartsWith("+91XXXXXX", person.GetProperty("maskedPhone").GetString()));
        var branches = page.GetProperty("branches").EnumerateArray().ToList();
        Assert.Equal([("PUBLISHED", "Koramangala", ""), ("ARCHIVED", null, "CHANGE_LIMIT")], branches.Select(branch =>
            (branch.GetProperty("status").GetString(), branch.GetProperty("localityName").GetString(),
                string.Join(",", branch.GetProperty("openFlags").EnumerateArray().Select(flag => flag.GetString())))));
        var move = page.GetProperty("history").EnumerateArray().First();
        Assert.Equal(("OPERATIONAL", "ACTIVE", "SUSPENDED", "FRAUD"), (move.GetProperty("dimension").GetString(),
            move.GetProperty("from").GetString(), move.GetProperty("to").GetString(),
            move.GetProperty("reasonCode").GetString()));
        // LOC-05: the published branch serves an area from home; its address is nowhere on the page.
        Assert.DoesNotContain("2nd Cross", page.GetRawText());
    }

    [Fact]
    public async Task The_next_admin_reads_why_a_branch_was_suspended_and_no_longer_once_it_is_lifted()
    {
        // OPS-01.3, security review R-2: nobody lifts a suspension blind.
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var (first, next) = (await steps.AdminAsync(), await steps.AdminAsync());
        var ready = await PublishedBranchAsync(host);
        var suspended = await OkAsync(await steps.ChangeAsync(first, "branches", ready.BranchId, "suspend",
            "SAFETY"));

        var page = await OkJsonAsync(host, next.Token, $"{Businesses}/{ready.BusinessId}");
        await OkAsync(await steps.ChangeAsync(next, "branches", ready.BranchId, "reinstate", "RESOLVED",
            suspended.GetProperty("version").GetInt32()));
        var lifted = await OkJsonAsync(host, next.Token, $"{Businesses}/{ready.BusinessId}");

        var suspension = Assert.Single(page.GetProperty("branches").EnumerateArray()).GetProperty("suspension");
        Assert.Equal(("SAFETY", EnforcementSteps.Note), (suspension.GetProperty("reasonCode").GetString(),
            suspension.GetProperty("note").GetString()));
        Assert.InRange(suspension.GetProperty("at").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Equal(JsonValueKind.Null, Assert.Single(lifted.GetProperty("branches").EnumerateArray())
            .GetProperty("suspension").ValueKind);
    }

    [Fact]
    public async Task A_listing_nobody_made_or_renamed_has_no_people_no_earlier_name_and_no_website()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET created_by = NULL WHERE id = @id", ready.BusinessId);
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE business_id = @id",
            ready.BusinessId);

        var page = await OkJsonAsync(host, moderator.Token, $"{Businesses}/{ready.BusinessId}");

        Assert.Empty(page.GetProperty("people").EnumerateArray());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (page.GetProperty("previousNames").ValueKind,
            page.GetProperty("suspension").ValueKind));
        Assert.Equal("""{"current":null,"previous":null,"isWaiting":false}""",
            page.GetProperty("website").GetRawText());
    }

    [Fact]
    public async Task A_party_to_it_and_a_missing_one_get_no_page()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ReadyBranchAsync(host);
        await GrantAsync(moderator.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);

        var party = await host.SendAsync(HttpMethod.Get, $"{Businesses}/{ready.BusinessId}", moderator.Token);
        var missing = await host.SendAsync(HttpMethod.Get, $"{Businesses}/{Guid.NewGuid()}", moderator.Token);

        await AssertProblemAsync(party, HttpStatusCode.Forbidden, "conflict_of_interest");
        await AssertNotFoundAsync(missing, "No such business.");
    }

    private async Task<ReadyBranch> NamedAsync(ProviderApiTestHost host, string name)
    {
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync($"UPDATE provider.businesses SET display_name = '{name}' WHERE id = @id",
            ready.BusinessId);
        return ready;
    }

    private static async Task<List<JsonElement>> FindAsync(ProviderApiTestHost host, string token, string typed) =>
        (await OkJsonAsync(host, token, $"{Businesses}?q={Uri.EscapeDataString(typed)}")).GetProperty("items")
        .EnumerateArray().ToList();
}
