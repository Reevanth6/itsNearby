using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 3: a branch's contacts (API-40.9; 01 §4.4; design §15.1, §15.3) and 01 §4.5's phone rule (DEC-050):
/// on a verified business a change of the public numbers takes effect at once, is audited without a number
/// (OPS-01.1), and the change after the limit flags the branch for staff.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchContactApiTests(PostgresFixture database) : BranchApiTestBase(database)
{
    private static readonly string[] Mobiles =
        ["+919876543210", "+919876543211", "+919876543212", "+919876543213", "+919876543214", "+919876543215"];

    private static object Phones(params string[] numbers) => new
    {
        contacts = numbers.Select((number, index) => new { kind = "PHONE", value = number, isPrimary = index == 0 })
    };

    private static object Contacts(params object[] contacts) => new { contacts };

    private static object Contact(string kind, string value, bool isPrimary = true) => new { kind, value, isPrimary };

    private static async Task<JsonElement> SetAsync(ProviderApiTestHost host, string token, JsonElement branch,
        object body)
    {
        var response = await PutAsync(host, token, branch, "contacts", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>A verified business's branch, run by its OWNER (a claim decision's state, set directly).</summary>
    private async Task<(ProviderApiTestHost Host, string Owner, JsonElement Branch)> VerifiedBranchAsync()
    {
        var host = Host();
        var creator = await host.SignInAsync();
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator, ServiceArea(businessId, Home())));
        await GrantAsync(owner.UserId, "OWNER", businessId, null);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @businessId::uuid",
                new { businessId });
        return (host, owner.Token, await ReadAsync(host, owner.Token, branch.GetProperty("id").GetGuid()));
    }

    /// <summary>Sets each set of numbers in turn, at each new version, and returns the last answer.</summary>
    private static async Task<JsonElement> SetInTurnAsync(ProviderApiTestHost host, string token, JsonElement branch,
        params object[] sets)
    {
        var current = branch;
        JsonElement saved = default;
        foreach (var set in sets)
        {
            saved = await SetAsync(host, token, current, set);
            current = await ReadAsync(host, token, branch.GetProperty("id").GetGuid());
        }
        return saved;
    }

    private async Task<PhoneRuleState> StateAsync(JsonElement branch)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var id = new { id = branch.GetProperty("id").GetGuid() };
        return new PhoneRuleState(
            await connection.ExecuteScalarAsync<string?>(
                "SELECT contact_review_reason FROM provider.branches WHERE id = @id", id),
            (await connection.QueryAsync<string[]>(
                "SELECT previous_phones FROM provider.branch_contact_changes WHERE branch_id = @id ORDER BY id",
                id)).ToList(),
            (await connection.QueryAsync<AuditRow>("""
                SELECT category, target_type AS targetType, target_id AS targetId, branch_id AS branchId,
                       diff::text AS diff
                FROM admin.audit_events WHERE action = 'BRANCH_PHONES_CHANGED' AND branch_id = @id ORDER BY occurred_at
                """, id)).ToList());
    }

    [Fact]
    public async Task The_owner_sets_contacts_and_reads_them_back()
    {
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        // Read back in a fixed order, not the order sent (UUIDv7 ids are ordered only to the millisecond): phones,
        // WhatsApp, email; the primary first within a kind, then by value.
        var response = await PutAsync(host, owner, branch, "contacts", Contacts(
            Contact("EMAIL", "ravi@example.com"), Contact("PHONE", "+918041234567", false),
            Contact("WHATSAPP", Mobiles[0]), Contact("PHONE", Mobiles[0])));
        var saved = await ProviderApiTestHost.JsonAsync(response);
        var read = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var version = branch.GetProperty("version").GetInt32() + 1;
        Assert.Equal((version, $"\"{version}\""), (saved.GetProperty("version").GetInt32(),
            response.Headers.ETag?.Tag));
        Assert.Equal([Mobiles[0], "+918041234567", Mobiles[0], "ravi@example.com"],
            saved.GetProperty("contacts").EnumerateArray().Select(contact => contact.GetProperty("value").GetString()));
        Assert.Equal(saved.GetProperty("contacts").GetRawText(), read.GetProperty("contacts").GetRawText());
        // Security review ST-053 S-3: the email, sent without isPublic, is private; the numbers are public.
        Assert.Equal([true, true, true, false],
            saved.GetProperty("contacts").EnumerateArray().Select(contact => contact.GetProperty("isPublic")
                .GetBoolean()));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(["PHONE", "PHONE", "WHATSAPP"], await connection.QueryAsync<string>("""
            SELECT kind FROM provider.branch_contacts
            WHERE branch_id = @id AND is_public AND source = 'PROVIDER' AND verified_at IS NULL ORDER BY kind
            """, new { id = branch.GetProperty("id").GetGuid() }));
    }

    [Fact]
    public async Task A_bad_set_changes_nothing()
    {
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        var response = await PutAsync(host, owner, branch, "contacts", Phones("98765 43210"));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Empty((await ReadAsync(host, owner, branch.GetProperty("id").GetGuid())).GetProperty("contacts")
            .EnumerateArray());
    }

    [Fact]
    public async Task The_fourth_phone_change_in_30_days_flags_the_branch_and_each_is_audited_without_a_number()
    {
        // 01 §4.5, DEC-050: the first numbers aren't a change; changes 1–3 are audited; the 4th flags the branch,
        // whose new numbers are public at once all the same.
        var (host, owner, branch) = await VerifiedBranchAsync();
        await using var _ = host;

        var afterThree = await SetInTurnAsync(host, owner, branch, Phones(Mobiles[0]), Phones(Mobiles[1]),
            Phones(Mobiles[2]), Phones(Mobiles[2], Mobiles[3]));
        var stateAfterThree = await StateAsync(branch);
        var current = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());
        var fourth = await SetAsync(host, owner, current, Phones(Mobiles[4]));
        var state = await StateAsync(branch);
        // A later save that changes no number leaves the flag for staff to clear.
        await SetAsync(host, owner, await ReadAsync(host, owner, branch.GetProperty("id").GetGuid()),
            Contacts(Contact("PHONE", Mobiles[4]), Contact("EMAIL", "ravi@example.com")));

        Assert.Null(stateAfterThree.ReviewReason);
        Assert.Equal(3, stateAfterThree.Audits.Count);
        Assert.Equal("PHONE_CHANGE_LIMIT", state.ReviewReason);
        Assert.Equal(Mobiles[4], Assert.Single(fourth.GetProperty("contacts").EnumerateArray())
            .GetProperty("value").GetString());
        Assert.Equal([[Mobiles[0]], [Mobiles[1]], [Mobiles[2]], [Mobiles[2], Mobiles[3]]], state.PreviousPhones);
        Assert.Equal(4, state.Audits.Count);
        Assert.All(state.Audits, audit => Assert.Equal(("OWNERSHIP", "BRANCH", branch.GetProperty("id").GetGuid()),
            (audit.Category, audit.TargetType, audit.TargetId)));
        Assert.All(state.Audits, audit => Assert.DoesNotContain("98765", audit.Diff));
        Assert.Equal("""{"to": 2, "from": 1, "count": 3, "reasonCode": null}""", state.Audits[2].Diff);
        Assert.Equal("""{"to": 1, "from": 2, "count": 4, "reasonCode": "PHONE_CHANGE_LIMIT"}""",
            state.Audits[3].Diff);
        Assert.Equal(afterThree.GetProperty("version").GetInt32() + 1, fourth.GetProperty("version").GetInt32());
        Assert.Equal("PHONE_CHANGE_LIMIT", (await StateAsync(branch)).ReviewReason);
    }

    [Fact]
    public async Task Changes_older_than_30_days_are_not_counted()
    {
        var (host, owner, branch) = await VerifiedBranchAsync();
        await using var _ = host;
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            for (var change = 0; change < 3; change++)
                await connection.ExecuteAsync("""
                    INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, occurred_at)
                    VALUES (@id, @branchId, ARRAY['+919876543299'], now() - interval '31 days')
                    """, new { id = Guid.CreateVersion7(), branchId = branch.GetProperty("id").GetGuid() });

        await SetInTurnAsync(host, owner, branch, Phones(Mobiles[0]), Phones(Mobiles[1]));

        var state = await StateAsync(branch);
        Assert.Null(state.ReviewReason);
        Assert.Contains("\"count\": 1", Assert.Single(state.Audits).Diff);
    }

    [Fact]
    public async Task The_same_numbers_in_another_order_or_a_new_email_are_not_a_phone_change()
    {
        var (host, owner, branch) = await VerifiedBranchAsync();
        await using var _ = host;

        await SetInTurnAsync(host, owner, branch,
            Contacts(Contact("PHONE", Mobiles[0]), Contact("PHONE", Mobiles[1], false)),
            Contacts(Contact("PHONE", Mobiles[1]), Contact("PHONE", Mobiles[0], false), Contact("WHATSAPP", Mobiles[1]),
                Contact("EMAIL", "ravi@example.com")),
            Contacts(Contact("PHONE", Mobiles[1]), Contact("PHONE", Mobiles[0], false),
                Contact("EMAIL", "ravi.plumbing@example.com")));

        var state = await StateAsync(branch);
        Assert.Empty(state.PreviousPhones);
        Assert.Empty(state.Audits);
    }

    [Fact]
    public async Task A_drafts_changes_are_not_counted()
    {
        // DEC-050: the rule guards a verified listing; a draft's numbers are no one else's yet.
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        await SetInTurnAsync(host, owner, branch, Mobiles.Select(number => Phones(number)).ToArray());

        var state = await StateAsync(branch);
        Assert.Null(state.ReviewReason);
        Assert.Empty(state.PreviousPhones);
        Assert.Empty(state.Audits);
    }

    [Fact]
    public async Task Nobody_else_sets_contacts_and_a_stale_or_missing_version_changes_nothing()
    {
        // API-04.2: 404 for anyone else, for any body; API-01.3: 428 and 412.
        var (host, owner, branch) = await VerifiedBranchAsync();
        await using var _ = host;
        var stranger = await host.SignInAsync();
        var path = $"{Branches}/{branch.GetProperty("id").GetString()}/contacts";

        var strangers = await PutAsync(host, stranger, branch, "contacts", Phones(Mobiles[5]));
        var strangersBad = await PutAsync(host, stranger, branch, "contacts", Phones("not a phone"));
        var withoutVersion = await host.SendAsync(HttpMethod.Put, path, owner, Phones(Mobiles[0]));
        await SetAsync(host, owner, branch, Phones(Mobiles[0]));
        var stale = await PutAsync(host, owner, branch, "contacts", Phones(Mobiles[1]));

        await AssertProblemAsync(strangers, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(strangersBad, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(withoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(Mobiles[0], Assert.Single((await ReadAsync(host, owner, branch.GetProperty("id").GetGuid()))
            .GetProperty("contacts").EnumerateArray()).GetProperty("value").GetString());
    }

    private sealed record PhoneRuleState(string? ReviewReason, List<string[]> PreviousPhones, List<AuditRow> Audits);

    private sealed record AuditRow(string Category, string TargetType, Guid TargetId, Guid BranchId, string Diff);
}
