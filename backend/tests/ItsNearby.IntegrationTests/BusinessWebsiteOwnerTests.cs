using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-121 (design §2, §5; DEC-107): a business's website for the people who run it (API-40.3, API-40.4), and what
/// customers get meanwhile (API-21.1).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessWebsiteOwnerTests(PostgresFixture database) : BusinessWebsiteTestBase(database)
{
    [Fact]
    public async Task A_saved_link_waits_and_customers_get_nothing_of_it()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var before = (await EventsAsync(ready.BranchId)).Count;

        var saved = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { website = Link });

        Assert.Equal(Link, saved.GetProperty("website").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("websiteReview").GetProperty("approved").ValueKind);
        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((Link, null, ready.Owner.UserId), (stored.Asked, stored.Approved, stored.AskedBy));
        Assert.Equal((false, null), await CustomersSeeAsync(host, ready.BranchId));
        // Asking changes nothing customers see, so no page is refreshed; the audit names the field.
        Assert.Equal(before, (await EventsAsync(ready.BranchId)).Count);
        Assert.Equal("{\"fields\": [\"WEBSITE\"]}",
            Assert.Single(await AuditRowsAsync("BUSINESS_PROFILE_CHANGED", ready.BusinessId)).Diff);
    }

    [Fact]
    public async Task Who_may_not_edit_the_business_gets_the_website_customers_get()
    {
        // Security ST-053 S-12, S-19: nor that another one is asked for.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        await AskAsync(host, ready, OtherLink);

        var owners = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            ready.Owner.Token));
        var managers = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            manager.Token));

        Assert.Equal((OtherLink, Link), (owners.GetProperty("website").GetString(),
            owners.GetProperty("websiteReview").GetProperty("approved").GetString()));
        Assert.Equal(Link, managers.GetProperty("website").GetString());
        Assert.False(managers.TryGetProperty("websiteReview", out _));
        Assert.DoesNotContain(OtherLink, managers.GetRawText());
    }

    [Fact]
    public async Task Taking_a_new_link_back_leaves_the_approved_one_and_nothing_waits()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        await AskAsync(host, ready, OtherLink);
        var before = (await EventsAsync(ready.BranchId)).Count;

        var saved = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { website = Link });

        Assert.Equal(Link, saved.GetProperty("website").GetString());
        Assert.False(saved.TryGetProperty("websiteReview", out _));
        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((Link, Link, null, null), (stored.Asked, stored.Approved, stored.AskedAt, stored.AskedBy));
        Assert.Equal(before, (await EventsAsync(ready.BranchId)).Count);
        await AssertProblemAsync(await ReadWebsiteAsync(host, moderator.Token, ready.BusinessId),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task Emptying_the_field_takes_an_approved_link_from_customers_at_once()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        await AskAsync(host, ready, OtherLink);
        var before = (await EventsAsync(ready.BranchId)).Count;

        var saved = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { website = "" });

        Assert.Equal(JsonValueKind.Null, saved.GetProperty("website").ValueKind);
        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((null, null, null, null, Link), (stored.Asked, stored.Approved, stored.AskedAt, stored.AskedBy,
            stored.Previous));
        Assert.NotNull(stored.PreviousEndedAt);
        Assert.Equal((false, null), await CustomersSeeAsync(host, ready.BranchId));
        var events = await EventsAsync(ready.BranchId);
        Assert.Equal(before + 1, events.Count);
        Assert.Equal(["business"], events[^1].ChangedFields);
    }

    [Fact]
    public async Task Emptying_a_link_nobody_approved_refreshes_nothing_and_keeps_no_previous_one()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host);
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;

        await PatchOkAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, new { website = "" });

        var stored = await WebsiteAsync(waiting.BusinessId);
        Assert.Equal((null, null, null, null), (stored.Asked, stored.AskedAt, stored.Previous,
            stored.PreviousEndedAt));
        Assert.Equal(before, (await EventsAsync(waiting.Ready.BranchId)).Count);
    }

    [Fact]
    public async Task Another_edit_keeps_the_waiting_link_s_place_in_the_line_and_a_new_link_starts_again()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "OWNER", waiting.BusinessId.ToString(), null);

        await PatchOkAsync(host, editor.Token, waiting.BusinessId, new { description = "Blouses", website = Link });
        var kept = await WebsiteAsync(waiting.BusinessId);
        var keptAt = await AskedAtAsync(waiting.BusinessId);
        await PatchOkAsync(host, editor.Token, waiting.BusinessId, new { website = OtherLink });
        var replaced = await WebsiteAsync(waiting.BusinessId);

        Assert.Equal((waiting.RequestedAt, waiting.Ready.Owner.UserId), (keptAt, kept.AskedBy));
        Assert.True(replaced.AskedAt > kept.AskedAt);
        Assert.Equal(editor.UserId, replaced.AskedBy);
    }

    [Fact]
    public async Task A_link_given_with_a_new_business_has_its_time_and_who_asked()
    {
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();

        var withLink = await CreateAsync(host, creator.Token, Link);
        var without = await CreateAsync(host, creator.Token, null);

        var asked = await WebsiteAsync(withLink);
        Assert.Equal((Link, null, creator.UserId), (asked.Asked, asked.Approved, asked.AskedBy));
        Assert.NotNull(asked.AskedAt);
        var none = await WebsiteAsync(without);
        Assert.Equal((null, null, null), (none.Asked, none.AskedAt, none.AskedBy));
        // A draft's link isn't checked yet, so its creator isn't told that it is.
        var draft = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(withLink), creator.Token));
        Assert.Equal(Link, draft.GetProperty("website").GetString());
        Assert.False(draft.TryGetProperty("websiteReview", out _));
    }

    [Fact]
    public async Task What_the_release_before_writes_is_never_public()
    {
        // Design §2, §3: during a rolling deployment it writes website_url alone. Emptied and filled again, the old
        // approval must not come back.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        const string earlierSave = "UPDATE provider.businesses SET website_url = {0} WHERE id = @id";

        await ExecuteAsync(string.Format(earlierSave, "NULL"), ready.BusinessId);
        var emptied = await CustomersSeeAsync(host, ready.BranchId);
        await ExecuteAsync(string.Format(earlierSave, $"'{OtherLink}'"), ready.BusinessId);
        var filledAgain = await CustomersSeeAsync(host, ready.BranchId);

        Assert.Equal(((false, null), (false, null)), (emptied, filledAgain));
        var item = await OkAsync(await ReadWebsiteAsync(host, moderator.Token, ready.BusinessId));
        Assert.Equal(OtherLink, item.GetProperty("pending").GetProperty("url").GetString());
    }

    [Fact]
    public async Task A_link_from_before_a_rule_stops_no_other_edit_but_is_not_taken_anew()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        const string old = "https://meera.example.in:8443/";
        await ExecuteAsync($"UPDATE provider.businesses SET website_url = '{old}' WHERE id = @id", ready.BusinessId);

        var saved = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "Blouses" });
        var refused = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { website = "https://meera.example.in:9443/" });

        Assert.Equal(("Blouses", old), (saved.GetProperty("description").GetString(),
            saved.GetProperty("website").GetString()));
        Assert.Equal([("website", "invalid")], await FieldErrorsAsync(refused));
    }

    [Fact]
    public async Task A_shop_closed_for_good_keeps_its_website_as_it_keeps_its_numbers()
    {
        // DEC-034: the pages show no buttons for it; the answer doesn't change.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);

        await ExecuteAsync("UPDATE provider.businesses SET operational_status = 'PERMANENTLY_CLOSED' WHERE id = @id",
            ready.BusinessId);

        Assert.Equal((true, Link), await CustomersSeeAsync(host, ready.BranchId));
    }

    private static async Task<Guid> CreateAsync(ProviderApiTestHost host, string token, string? website)
    {
        var created = await CreatedAsync(await host.PostAsync(Businesses, token, new
        {
            displayName = "Meera Designs", primaryCategoryId = ProfileSeed.Plumbing, website,
            acknowledgeDuplicates = true
        }));
        return created.GetProperty("id").GetGuid();
    }
}
