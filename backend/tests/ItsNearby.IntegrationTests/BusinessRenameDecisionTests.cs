using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0b: the staff decision on a waiting rename (design §21.3, §22.1, §22.3, §22.4, §24; DEC-055,
/// DEC-056; OPS-01.1, OPS-01.3; security ST-051 S-14).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessRenameDecisionTests(PostgresFixture database) : BusinessRenameTestBase(database)
{
    [Fact]
    public async Task Approve_makes_the_names_public_keeps_the_replaced_ones_and_fans_out_once_per_published_branch()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host);
        // A draft sibling is not public, so it gets no event (design §17.2).
        var draftId = await StorefrontOfAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, "Meera East");
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var answer = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt, "MINOR_CHANGE")));

        var names = await NamesAsync(waiting.BusinessId);
        Assert.Equal((waiting.BusinessId, names.Version), (answer.BusinessId, answer.Version));
        Assert.True(names.IsClear);
        Assert.Equal((NewName, NewNameKn, waiting.PublicName, null),
            (names.DisplayName, names.DisplayNameKn, names.PreviousDisplayName, names.PreviousDisplayNameKn));
        Assert.NotNull(names.PreviousNameReplacedAt);
        Assert.Equal(NewName, await ScalarAsync<string>(
            "SELECT business_name FROM provider.v_public_branches WHERE branch_id = @id", waiting.Ready.BranchId));
        var events = await EventsAsync(waiting.Ready.BranchId);
        Assert.Equal(before + 1, events.Count);
        Assert.Equal(["business"], events[^1].ChangedFields);
        Assert.Empty(await EventsAsync(draftId));
        var audit = Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_APPROVED"));
        Assert.Equal(("MODERATION", "BUSINESS", waiting.BusinessId, moderator.UserId, "MODERATOR", "MINOR_CHANGE"),
            (audit.Category, audit.TargetType, audit.BusinessId, audit.ActorId, audit.ActorRole, audit.ReasonCode));
        Assert.Equal("{\"fields\": [\"DISPLAY_NAME\", \"DISPLAY_NAME_KN\"]}", audit.Diff);
        var decided = Assert.Single(await DecidedEventsAsync(waiting.BusinessId));
        Assert.Equal(new Dictionary<string, string>
        {
            ["businessId"] = waiting.BusinessId.ToString(), ["decision"] = "APPROVE", ["reasonCode"] = "MINOR_CHANGE"
        }, JsonSerializer.Deserialize<Dictionary<string, string>>(decided));
        await AssertProblemAsync(await ReadRenameAsync(host, moderator.Token, waiting.BusinessId),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_later_approved_rename_keeps_only_the_last_replaced_names_and_staff_see_them_meanwhile()
    {
        // DEC-056: the item shows the names before the last approved rename; a later approve overwrites them.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt)));
        var again = await PatchOkAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId,
            new { displayName = "Meera Designs" });
        var requestedAt = again.GetProperty("pendingName").GetProperty("requestedAt").GetDateTimeOffset();

        var item = await OkAsync(await ReadRenameAsync(host, moderator.Token, waiting.BusinessId));
        var admin = await steps.AdminAsync();
        await DecidedAsync(await DecideAsync(host, admin.Token, waiting.BusinessId, Approve(requestedAt)));

        var previous = item.GetProperty("previous");
        var lastReplacedAt = (await NamesAsync(waiting.BusinessId)).PreviousNameReplacedAt;
        Assert.Equal((waiting.PublicName, JsonValueKind.Null), (previous.GetProperty("displayName").GetString(),
            previous.GetProperty("displayNameKn").ValueKind));
        Assert.True(previous.GetProperty("replacedAt").GetDateTimeOffset() <=
                    new DateTimeOffset(DateTime.SpecifyKind(lastReplacedAt!.Value, DateTimeKind.Utc)));
        var names = await NamesAsync(waiting.BusinessId);
        Assert.Equal(("Meera Designs", NewNameKn, NewName, NewNameKn),
            (names.DisplayName, names.DisplayNameKn, names.PreviousDisplayName, names.PreviousDisplayNameKn));
        var second = (await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_APPROVED"))[^1];
        Assert.Equal(("PLATFORM_ADMIN", "{\"fields\": [\"DISPLAY_NAME\"]}"), (second.ActorRole, second.Diff));
    }

    [Fact]
    public async Task A_rename_of_the_Kannada_name_alone_is_audited_as_that_field_alone()
    {
        // Design §22.4: the fields are those the rename changes.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var renamed = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayNameKn = NewNameKn });
        var requestedAt = renamed.GetProperty("pendingName").GetProperty("requestedAt").GetDateTimeOffset();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        await DecidedAsync(await DecideAsync(host, moderator.Token, ready.BusinessId, Approve(requestedAt)));

        var names = await NamesAsync(ready.BusinessId);
        Assert.Equal((NewNameKn, null), (names.DisplayNameKn, names.PreviousDisplayNameKn));
        var audit = Assert.Single(await BusinessAuditsAsync(ready.BusinessId, "BUSINESS_RENAME_APPROVED"));
        Assert.Equal("{\"fields\": [\"DISPLAY_NAME_KN\"]}", audit.Diff);
    }

    [Fact]
    public async Task Reject_keeps_the_public_name_and_records_the_masked_note()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host);
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var answer = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Reject(waiting.RequestedAt, "IMPERSONATION", NoteWithPhone)));

        var names = await NamesAsync(waiting.BusinessId);
        Assert.Equal(names.Version, answer.Version);
        Assert.True(names.IsClear);
        Assert.Equal((waiting.PublicName, null, null), (names.DisplayName, names.PreviousDisplayName,
            names.PreviousNameReplacedAt));
        Assert.Equal(before, (await EventsAsync(waiting.Ready.BranchId)).Count);
        var audit = Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_REJECTED"));
        Assert.Equal(("MODERATION", "IMPERSONATION", MaskedNote), (audit.Category, audit.ReasonCode,
            audit.ReasonText));
        var decided = Assert.Single(await DecidedEventsAsync(waiting.BusinessId));
        Assert.Contains("\"REJECT\"", decided);
        Assert.All(new[] { audit.Diff, decided }, text =>
        {
            Assert.DoesNotContain(NewName, text);
            Assert.DoesNotContain(waiting.PublicName, text);
            Assert.DoesNotContain("9876543210", text);
        });
    }

    [Fact]
    public async Task A_bad_request_is_refused_before_anything_is_read()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        object[] bad =
        [
            new { decision = "CLEAR", reasonCode = "MATCHES_BUSINESS", requestedAt = waiting.RequestedAt },
            Approve(waiting.RequestedAt, "MISLEADING"),
            Reject(waiting.RequestedAt, "MATCHES_BUSINESS"),
            Reject(waiting.RequestedAt, note: "Too short"),
            Approve(waiting.RequestedAt, note: new string('a', 501)),
            Approve(null)
        ];

        foreach (var body in bad)
            await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId, body),
                HttpStatusCode.BadRequest, "validation_failed");
        var noKey = await host.SendAsync(HttpMethod.Post, $"{RenamePath(waiting.BusinessId)}/decision",
            moderator.Token, Approve(waiting.RequestedAt));

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal(NewName, (await NamesAsync(waiting.BusinessId)).PendingDisplayName);
    }

    [Fact]
    public async Task No_waiting_rename_is_404_and_a_stale_request_time_is_409_with_nothing_written()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var plain = await ReadyBranchAsync(host);
        var archived = await WaitingRenameAsync(host, isPublished: false);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", archived.BusinessId);

        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Guid.NewGuid(),
            Approve(waiting.RequestedAt)), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, plain.BusinessId,
            Approve(waiting.RequestedAt)), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, archived.BusinessId,
            Approve(archived.RequestedAt)), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(NewName, (await NamesAsync(archived.BusinessId)).PendingDisplayName);
        var before = await NamesAsync(waiting.BusinessId);
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt.AddTicks(-10))), HttpStatusCode.Conflict, "conflict");

        Assert.Equal(before, await NamesAsync(waiting.BusinessId));
        Assert.Empty(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_APPROVED"));
        Assert.Empty(await DecidedEventsAsync(waiting.BusinessId));
    }

    [Fact]
    public async Task A_business_no_longer_verified_has_its_rename_dropped_audited_and_announced_with_409()
    {
        // Architect §22.1 A1 and the b0b review (ARC-05): the decision acts only on VERIFIED; the drop is committed
        // with its own audit row and event, and nothing is decided. Security S-26: a staff member with a role is
        // refused first and drops nothing.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host);
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        var withRole = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(withRole.UserId, waiting.BusinessId);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id",
            waiting.BusinessId);
        var before = (await EventsAsync(waiting.Ready.BranchId)).Count;

        await AssertProblemAsync(await DecideAsync(host, withRole.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt)), HttpStatusCode.Forbidden, "conflict_of_interest");
        Assert.Equal(NewName, (await NamesAsync(waiting.BusinessId)).PendingDisplayName);
        Assert.Empty(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_DROPPED"));
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Reject(waiting.RequestedAt)), HttpStatusCode.Conflict, "rename_dropped");

        var names = await NamesAsync(waiting.BusinessId);
        Assert.True(names.IsClear);
        Assert.Equal((waiting.PublicName, null), (names.DisplayName, names.PreviousDisplayName));
        var dropped = Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_DROPPED"));
        Assert.Equal(("MODERATION", "BUSINESS", moderator.UserId, "MODERATOR", "NOT_VERIFIED", null),
            (dropped.Category, dropped.TargetType, dropped.ActorId, dropped.ActorRole, dropped.ReasonCode,
                dropped.ReasonText));
        Assert.Equal("{\"fields\": [\"DISPLAY_NAME\", \"DISPLAY_NAME_KN\"]}", dropped.Diff);
        foreach (var action in new[] { "BUSINESS_RENAME_APPROVED", "BUSINESS_RENAME_REJECTED",
                     "BUSINESS_RENAME_WITHDRAWN" })
            Assert.Empty(await BusinessAuditsAsync(waiting.BusinessId, action));
        var decided = Assert.Single(await DecidedEventsAsync(waiting.BusinessId));
        Assert.Equal(new Dictionary<string, string>
        {
            ["businessId"] = waiting.BusinessId.ToString(), ["decision"] = "DROP", ["reasonCode"] = "NOT_VERIFIED"
        }, JsonSerializer.Deserialize<Dictionary<string, string>>(decided));
        Assert.Equal(before, (await EventsAsync(waiting.Ready.BranchId)).Count);
    }

    [Fact]
    public async Task After_an_approve_no_provider_or_public_answer_holds_the_old_name()
    {
        // Security S-26, DEC-056: the replaced name is kept for staff only.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", waiting.BusinessId.ToString(), waiting.Ready.BranchId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt)));

        var answers = new List<string>();
        foreach (var token in new[] { waiting.Ready.Owner.Token, manager.Token })
            answers.Add((await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(waiting.BusinessId),
                token))).GetRawText());
        var publicProfile = await host.Auth.Client.GetAsync($"/v1/businesses/{waiting.BusinessId}");
        Assert.Equal(HttpStatusCode.OK, publicProfile.StatusCode);
        answers.Add(await publicProfile.Content.ReadAsStringAsync());

        Assert.All(answers, answer =>
        {
            Assert.Contains(NewName, answer);
            Assert.DoesNotContain(waiting.PublicName, answer);
            Assert.DoesNotContain("previous", answer, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task A_staff_member_who_holds_a_role_claims_the_business_or_asked_for_the_rename_may_not_decide()
    {
        // Security ST-051 S-14 (01 "Platform staff vs business roles", J10): 403 comes before the stale 409.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var steps = new VerificationSteps(host, Database);
        var withRole = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(withRole.UserId, waiting.BusinessId);
        var claimant = await steps.StaffAsync();
        await steps.ExecuteAsync("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
            VALUES (@id, @businessId, @claimant, 'RECLAIM_UNMANAGED', 'OWNER', 'SUBMITTED');
            """, new { id = Guid.CreateVersion7(), businessId = waiting.BusinessId, claimant = claimant.UserId });
        var requester = await steps.StaffAsync();
        await steps.ExecuteAsync(
            "UPDATE provider.businesses SET name_review_requested_by = @requester WHERE id = @businessId",
            new { requester = requester.UserId, businessId = waiting.BusinessId });

        foreach (var party in new[] { withRole, claimant, requester })
        {
            await AssertProblemAsync(await DecideAsync(host, party.Token, waiting.BusinessId,
                Approve(waiting.RequestedAt.AddTicks(-10))), HttpStatusCode.Forbidden, "conflict_of_interest");
            await AssertProblemAsync(await DecideAsync(host, party.Token, waiting.BusinessId,
                Approve(waiting.RequestedAt)), HttpStatusCode.Forbidden, "conflict_of_interest");
        }

        // A decided claim no longer counts.
        await steps.ExecuteAsync("UPDATE provider.claims SET status = 'REJECTED' WHERE business_id = @BusinessId",
            new { waiting.BusinessId });
        await DecidedAsync(await DecideAsync(host, claimant.Token, waiting.BusinessId,
            Reject(waiting.RequestedAt)));
    }

    [Fact]
    public async Task A_replayed_decision_answers_the_same_and_decides_once()
    {
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var key = Guid.NewGuid().ToString();

        var first = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt), key));
        var replay = await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(waiting.RequestedAt), key));

        Assert.Equal(first, replay);
        Assert.Single(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_APPROVED"));
        Assert.Single(await DecidedEventsAsync(waiting.BusinessId));
    }
}
