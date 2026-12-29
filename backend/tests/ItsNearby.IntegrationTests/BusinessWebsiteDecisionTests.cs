using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-121 (design §5; DEC-107): staff approve or refuse the link a business asked for. What customers get, what is
/// recorded, and who may not decide (OPS-01.1, OPS-01.3, J10).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessWebsiteDecisionTests(PostgresFixture database) : BusinessWebsiteTestBase(database)
{
    [Fact]
    public async Task Approve_shows_customers_the_link_and_tells_each_published_branch_once()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host);
        // A draft sibling is not public, so it gets no event.
        var draftId = await StorefrontOfAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, "Meera East");
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;
        var seenBefore = await CustomersSeeAsync(host, waiting.Ready.BranchId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var answer = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(Link, waiting.RequestedAt, "OWN_PAGE_ELSEWHERE")));

        var stored = await WebsiteAsync(waiting.BusinessId);
        Assert.Equal(new StoredWebsite(Link, Link, null, null, null, null, answer.Version), stored);
        Assert.Equal(waiting.BusinessId, answer.BusinessId);
        Assert.Equal(((false, null), (true, Link)),
            (seenBefore, await CustomersSeeAsync(host, waiting.Ready.BranchId)));
        var events = await EventsAsync(waiting.Ready.BranchId);
        Assert.Equal(before + 1, events.Count);
        Assert.Equal(["business"], events[^1].ChangedFields);
        Assert.Empty(await EventsAsync(draftId));
        var audit = Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_WEBSITE_APPROVED"));
        Assert.Equal(new BusinessAuditRow("MODERATION", "BUSINESS", waiting.BusinessId, moderator.UserId, "MODERATOR",
            "OWN_PAGE_ELSEWHERE", null, null), audit);
        Assert.Equal("APPROVE OWN_PAGE_ELSEWHERE", await DecidedEventAsync(waiting.BusinessId));
        await AssertProblemAsync(await ReadWebsiteAsync(host, moderator.Token, waiting.BusinessId),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_later_approval_keeps_the_link_it_replaced_for_staff()
    {
        // DEC-107 item 6: a complaint may be about the page customers saw yesterday.
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var ready = await ApprovedWebsiteAsync(host, await steps.StaffAsync());
        var waiting = await AskAsync(host, ready, OtherLink);
        var seenMeanwhile = await CustomersSeeAsync(host, ready.BranchId);
        var admin = await steps.AdminAsync();
        var whileItWaits = await OkJsonAsync(host, admin.Token, $"/v1/admin/businesses/{ready.BusinessId}");

        await DecidedAsync(await DecideAsync(host, admin.Token, ready.BusinessId,
            Approve(OtherLink, waiting.RequestedAt)));

        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((OtherLink, OtherLink, Link), (stored.Asked, stored.Approved, stored.Previous));
        Assert.NotNull(stored.PreviousEndedAt);
        Assert.Equal(((true, Link), (true, OtherLink)),
            (seenMeanwhile, await CustomersSeeAsync(host, ready.BranchId)));
        Assert.Equal("PLATFORM_ADMIN",
            (await BusinessAuditsAsync(ready.BusinessId, "BUSINESS_WEBSITE_APPROVED"))[^1].ActorRole);
        var page = await OkJsonAsync(host, admin.Token, $"/v1/admin/businesses/{ready.BusinessId}");
        var website = page.GetProperty("website");
        Assert.Equal((Link, JsonValueKind.Null, true), (
            whileItWaits.GetProperty("website").GetProperty("current").GetProperty("url").GetString(),
            whileItWaits.GetProperty("website").GetProperty("previous").ValueKind,
            whileItWaits.GetProperty("website").GetProperty("isWaiting").GetBoolean()));
        Assert.Equal((OtherLink, "couture.example.in", Link, false),
            (website.GetProperty("current").GetProperty("url").GetString(),
                website.GetProperty("current").GetProperty("host").GetString(),
                website.GetProperty("previous").GetProperty("url").GetString(),
                website.GetProperty("isWaiting").GetBoolean()));
    }

    [Fact]
    public async Task A_refused_first_link_goes_and_the_note_is_masked()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host);
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var answer = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Reject(Link, waiting.RequestedAt, note: NoteWithPhone)));

        Assert.Equal(new StoredWebsite(null, null, null, null, null, null, answer.Version),
            await WebsiteAsync(waiting.BusinessId));
        Assert.Equal((false, null), await CustomersSeeAsync(host, waiting.Ready.BranchId));
        Assert.Equal(before, (await EventsAsync(waiting.Ready.BranchId)).Count);
        var audit = Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_WEBSITE_REJECTED"));
        Assert.Equal(("MODERATION", "OTHER_BUSINESS", MaskedNote), (audit.Category, audit.ReasonCode,
            audit.ReasonText));
        Assert.Equal("REJECT OTHER_BUSINESS", await DecidedEventAsync(waiting.BusinessId));
    }

    [Fact]
    public async Task A_refused_new_link_leaves_the_approved_one()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        var waiting = await AskAsync(host, ready, OtherLink);

        await DecidedAsync(await DecideAsync(host, moderator.Token, ready.BusinessId,
            Reject(OtherLink, waiting.RequestedAt)));

        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((Link, Link, null, null, null), (stored.Asked, stored.Approved, stored.AskedAt, stored.AskedBy,
            stored.Previous));
        Assert.Equal((true, Link), await CustomersSeeAsync(host, ready.BranchId));
    }

    [Fact]
    public async Task No_audit_row_and_no_event_holds_a_link()
    {
        // ARC-09.1, OPS-01.1.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        var waiting = await AskAsync(host, ready, OtherLink);
        await DecidedAsync(await DecideAsync(host, moderator.Token, ready.BusinessId,
            Reject(OtherLink, waiting.RequestedAt)));
        await DecidedAsync(await RemoveAsync(host, moderator.Token, ready.BusinessId, Removal(Link)));

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var records = (await connection.QueryAsync<string>("""
            SELECT to_jsonb(audit)::text FROM admin.audit_events audit WHERE business_id = @BusinessId
            UNION ALL
            SELECT to_jsonb(event)::text FROM platform.outbox_events event
            WHERE aggregate_id IN (@BusinessId, @BranchId)
            """, new { ready.BusinessId, ready.BranchId })).ToList();

        Assert.True(records.Count > 5);
        Assert.All(records, record => Assert.DoesNotContain("example.in", record));
    }

    [Fact]
    public async Task A_bad_request_is_refused_before_anything_is_read()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var at = waiting.RequestedAt;
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        object[] bad =
        [
            new { decision = "REMOVE", reasonCode = "OTHER", note = "Not one of the two.", website = Link,
                requestedAt = at },
            Approve(Link, at, "OTHER_BUSINESS"),
            Reject(Link, at, "OWN_WEBSITE"),
            Reject(Link, at, note: "Too short"),
            Approve(Link, at, note: new string('a', 501)),
            Approve(null, at),
            Approve(Link, null)
        ];

        foreach (var body in bad)
            await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId, body),
                HttpStatusCode.BadRequest, "validation_failed");
        foreach (var body in new[] { Removal(null), Removal(Link, "OWN_WEBSITE"), Removal(Link, note: null) })
            await AssertProblemAsync(await RemoveAsync(host, moderator.Token, waiting.BusinessId, body),
                HttpStatusCode.BadRequest, "validation_failed");
        foreach (var path in new[] { "decision", "removal" })
        {
            var body = path == "decision" ? Approve(Link, at) : Removal(Link);
            var noKey = await host.SendAsync(HttpMethod.Post, $"{WebsitePath(waiting.BusinessId)}/{path}",
                moderator.Token, body);
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        }

        Assert.Equal((Link, null), ((await WebsiteAsync(waiting.BusinessId)).Asked,
            (await WebsiteAsync(waiting.BusinessId)).Approved));
    }

    [Fact]
    public async Task Nothing_waiting_is_404_and_another_link_or_time_is_409_with_nothing_written()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var approved = await ApprovedWebsiteAsync(host, moderator, isPublished: false);
        async Task AssertNothingWaitsAsync(Guid businessId) => await AssertProblemAsync(await DecideAsync(host,
            moderator.Token, businessId, Approve(Link, waiting.RequestedAt)), HttpStatusCode.NotFound, "not_found");

        await AssertNothingWaitsAsync(Guid.NewGuid());
        await AssertNothingWaitsAsync(approved.BusinessId);
        foreach (var (state, back) in new[]
                 {
                     ("verification_status = 'REVOKED'", "verification_status = 'VERIFIED'"),
                     ("archived_at = now()", "archived_at = NULL")
                 })
        {
            await ExecuteAsync($"UPDATE provider.businesses SET {state} WHERE id = @id", waiting.BusinessId);
            await AssertNothingWaitsAsync(waiting.BusinessId);
            await ExecuteAsync($"UPDATE provider.businesses SET {back} WHERE id = @id", waiting.BusinessId);
        }

        var before = await WebsiteAsync(waiting.BusinessId);
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(OtherLink, waiting.RequestedAt)), HttpStatusCode.Conflict, "conflict");
        // The same link refused and asked for again meanwhile: only its time tells.
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(Link, waiting.RequestedAt.AddTicks(-10))), HttpStatusCode.Conflict, "conflict");

        Assert.Equal(before, await WebsiteAsync(waiting.BusinessId));
        Assert.Empty(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_WEBSITE_APPROVED"));
        Assert.Empty(await PayloadsAsync("BusinessWebsiteDecided", waiting.BusinessId));
    }

    [Fact]
    public async Task A_link_from_before_a_rule_can_only_be_refused()
    {
        // Design §4: it was stored by an earlier release. Without its own time, its business's stands in.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        const string old = "https://meera.example.in:8443/";
        await ExecuteAsync($"UPDATE provider.businesses SET website_url = '{old}' WHERE id = @id", ready.BusinessId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var item = await OkAsync(await ReadWebsiteAsync(host, moderator.Token, ready.BusinessId));
        var requestedAt = item.GetProperty("requestedAt").GetDateTimeOffset();

        var refused = await ProblemAsync(await DecideAsync(host, moderator.Token, ready.BusinessId,
            Approve(old, requestedAt)), HttpStatusCode.UnprocessableEntity);
        var storedAfter = await WebsiteAsync(ready.BusinessId);
        await DecidedAsync(await DecideAsync(host, moderator.Token, ready.BusinessId, Reject(old, requestedAt)));

        Assert.Equal("website_not_allowed", refused.GetProperty("code").GetString());
        Assert.DoesNotContain("meera", refused.GetRawText());
        Assert.Equal((old, null), (storedAfter.Asked, storedAfter.Approved));
        Assert.Equal(await ScalarAsync<DateTime>("SELECT created_at FROM provider.businesses WHERE id = @id",
            ready.BusinessId), requestedAt.UtcDateTime);
        Assert.Null((await WebsiteAsync(ready.BusinessId)).Asked);
    }

    [Fact]
    public async Task Nobody_with_a_part_in_the_business_decides_on_its_link()
    {
        // OPS-01.4, J10, ST-081's wide rule: a role now or before, its creator, a claim in any status, or whoever asked
        // for the link; refused before a stale request is.
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var ready = await ApprovedWebsiteAsync(host, await steps.StaffAsync(), isPublished: false);
        var waiting = await AskAsync(host, ready, OtherLink);
        var (withRole, claimant, creator, asker) = (await steps.StaffAsync(), await steps.StaffAsync(),
            await steps.StaffAsync(), await steps.StaffAsync());
        await steps.GrantBusinessRoleAsync(withRole.UserId, ready.BusinessId);
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @id "
                           + "AND business_id IS NOT NULL", withRole.UserId);
        await steps.ExecuteAsync("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
            VALUES (@id, @BusinessId, @claimant, 'RECLAIM_UNMANAGED', 'OWNER', 'REJECTED');
            UPDATE provider.businesses SET created_by = @creator, website_asked_by = @asker WHERE id = @BusinessId;
            """, new
        {
            id = Guid.CreateVersion7(), ready.BusinessId, claimant = claimant.UserId, creator = creator.UserId,
            asker = asker.UserId
        });

        foreach (var party in new[] { withRole, claimant, creator, asker })
        {
            await AssertProblemAsync(await DecideAsync(host, party.Token, ready.BusinessId,
                Approve(Link, waiting.RequestedAt)), HttpStatusCode.Forbidden, "conflict_of_interest");
            await AssertProblemAsync(await RemoveAsync(host, party.Token, ready.BusinessId, Removal(OtherLink)),
                HttpStatusCode.Forbidden, "conflict_of_interest");
        }

        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((OtherLink, Link), (stored.Asked, stored.Approved));
    }

    [Fact]
    public async Task A_replayed_decision_answers_the_same_and_decides_once()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var key = Guid.NewGuid().ToString();
        var body = Approve(Link, waiting.RequestedAt);

        var first = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId, body, key));
        var replay = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId, body, key));

        Assert.Equal(first, replay);
        Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_WEBSITE_APPROVED"));
        Assert.Equal("APPROVE OWN_WEBSITE", await DecidedEventAsync(waiting.BusinessId));
    }

    [Fact]
    public async Task Staff_stop_showing_a_link_and_the_shop_stays()
    {
        // DEC-107 item 5: a site that was sold, or turned bad.
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        var before = (await EventsAsync(ready.BranchId)).Count;
        await ExecuteAsync("DELETE FROM platform.outbox_events WHERE type = 'BusinessWebsiteDecided' "
                           + "AND aggregate_id = @id", ready.BusinessId);

        var answer = await DecidedAsync(await RemoveAsync(host, moderator.Token, ready.BusinessId,
            Removal(Link, note: NoteWithPhone)));

        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((null, null, Link, answer.Version), (stored.Asked, stored.Approved, stored.Previous,
            stored.Version));
        Assert.NotNull(stored.PreviousEndedAt);
        Assert.Equal((false, null), await CustomersSeeAsync(host, ready.BranchId));
        Assert.Equal(before + 1, (await EventsAsync(ready.BranchId)).Count);
        var audit = Assert.Single(await BusinessAuditsAsync(ready.BusinessId, "BUSINESS_WEBSITE_REMOVED"));
        Assert.Equal(("MODERATION", "MODERATOR", "UNSAFE_OR_ADULT", MaskedNote), (audit.Category, audit.ActorRole,
            audit.ReasonCode, audit.ReasonText));
        Assert.Equal("REMOVE UNSAFE_OR_ADULT", await DecidedEventAsync(ready.BusinessId));
        await AssertProblemAsync(await RemoveAsync(host, moderator.Token, ready.BusinessId, Removal(Link)),
            HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData("operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE', suspension_reason = 'FRAUD'")]
    [InlineData("verification_status = 'REVOKED'")]
    public async Task A_link_is_removed_whatever_the_business_s_state_and_another_one_goes_on_waiting(string state)
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator);
        var waiting = await AskAsync(host, ready, OtherLink);
        await ExecuteAsync($"UPDATE provider.businesses SET {state} WHERE id = @id", ready.BusinessId);

        var other = await RemoveAsync(host, moderator.Token, ready.BusinessId, Removal(OtherLink));
        await DecidedAsync(await RemoveAsync(host, moderator.Token, ready.BusinessId, Removal(Link)));

        await AssertProblemAsync(other, HttpStatusCode.Conflict, "conflict");
        var stored = await WebsiteAsync(ready.BusinessId);
        Assert.Equal((OtherLink, null, Link), (stored.Asked, stored.Approved, stored.Previous));
        Assert.Equal(waiting.RequestedAt, await AskedAtAsync(ready.BusinessId));
        Assert.Equal(JsonValueKind.Null, (await OkJsonAsync(host, moderator.Token,
            $"/v1/admin/businesses/{ready.BusinessId}")).GetProperty("website").GetProperty("current").ValueKind);
    }
}
