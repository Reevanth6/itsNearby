using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 5: staff decisions on flagged branches (design §26.4, §31; architect F1, F5, F8, F9; security S-13,
/// S-14, S-16; DEC-053 items 1 and 2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchReviewDecisionTests(PostgresFixture database) : BranchReviewTestBase(database)
{
    [Fact]
    public async Task Clearing_a_published_shops_move_makes_it_public_and_tells_search_the_owner_and_the_audit()
    {
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await VersionAsync(shop.BranchId);

        var response = await DecideAsync(host, moderator.Token, Locations, shop.BranchId,
            Clear("OWNER_CONFIRMED", NoteWithPhone), version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var answer = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal((shop.BranchId, version + 1),
            (answer.GetProperty("branchId").GetGuid(), answer.GetProperty("version").GetInt32()));
        var flags = await FlagsAsync(shop.BranchId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal((TwoKilometresNorth, "1, 100 Feet Road", Jayanagar, MovedPincode, "OWNER_GPS", version + 1),
            (((double, double))(flags.PublicLat!.Value, flags.PublicLon!.Value), flags.PublicAddressText,
                flags.LocalityId, flags.Pincode, flags.LocationSource, flags.Version));
        Assert.NotNull(flags.ConfirmedAt);
        // F5: BranchUpdated names what changed, at the new version.
        var updated = (await EventsAsync(shop.BranchId))[^1];
        Assert.Equal(["location", "locality"], updated.ChangedFields);
        Assert.Equal(("PUBLISHED", version + 1), (updated.Status, updated.SourceVersion));
        // DEC-053 item 2: codes only, never the point, the address or the note.
        Assert.Equal([$$"""{"branchId": "{{shop.BranchId}}", "decision": "CLEAR", "businessId": "{{shop.BusinessId}}"""
                      + "\", \"flagReason\": \"MOVED_FAR\", \"reasonCode\": \"OWNER_CONFIRMED\"}"],
            await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided"));
        // S-16: the staff code, the masked note, a diff of codes and counts.
        var audit = Assert.Single(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_CLEARED"));
        Assert.Equal(new DecisionAuditRow("MODERATION", "BRANCH", shop.BranchId, shop.BusinessId, moderator.UserId,
            "MODERATOR", "OWNER_CONFIRMED", MaskedNote,
            """{"count": 1, "status": "PUBLISHED", "flagReason": "MOVED_FAR", "movedMetres": 1991}"""), audit);
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT count(*) FROM provider.v_public_branches
            WHERE branch_id = @id AND locality_id = '0193a000-0000-7000-8000-000000000003'
            """, shop.BranchId));
    }

    [Fact]
    public async Task Clearing_a_hybrids_move_moves_its_radius_with_it()
    {
        // Design §15.2: a radius drawn around the shop follows it once the point is public.
        await using var host = Host();
        var shop = await WaitingShopAsync(host, isHybrid: true);
        var admin = await new VerificationSteps(host, Database).AdminAsync();

        var response = await DecideAsync(host, admin.Token, Locations, shop.BranchId, Clear());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["location", "locality", "serviceAreas"], (await EventsAsync(shop.BranchId))[^1].ChangedFields);
        Assert.Equal(TwoKilometresNorth, await CentreAsync(shop.BranchId));
        Assert.Equal("PLATFORM_ADMIN",
            Assert.Single(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_CLEARED")).ActorRole);
    }

    [Fact]
    public async Task Rejecting_a_published_shops_move_keeps_its_point_locality_and_pincode_together()
    {
        // S-13, F4: REJECT leaves a consistent row; nothing public changed, so no BranchUpdated.
        await using var host = Host();
        var shop = await WaitingShopAsync(host, isHybrid: true);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var before = await FlagsAsync(shop.BranchId);
        var events = (await EventsAsync(shop.BranchId)).Count;

        var response = await DecideAsync(host, moderator.Token, Locations, shop.BranchId,
            Reject("SUSPECTED_TAKEOVER", "Looks like a takeover; escalated to an admin."));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var flags = await FlagsAsync(shop.BranchId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal((before.PublicPoint, before.PublicAddressText, Koramangala, "560034", before.Version + 1),
            (flags.PublicPoint, flags.PublicAddressText, flags.LocalityId, flags.Pincode, flags.Version));
        Assert.Equal(events, (await EventsAsync(shop.BranchId)).Count);
        Assert.Equal(AtTheShop, await CentreAsync(shop.BranchId));
        Assert.Contains("\"decision\": \"REJECT\"",
            Assert.Single(await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided")));
        var audit = Assert.Single(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_REJECTED"));
        Assert.Equal(("MODERATION", "SUSPECTED_TAKEOVER"), (audit.Category, audit.ReasonCode));
    }

    [Theory]
    [InlineData("CLEAR")]
    [InlineData("REJECT")]
    public async Task A_hidden_shops_waiting_point_is_decided_without_telling_search(string decision)
    {
        // F1: a HIDDEN branch's point waits like a published one's; REJECT keeps its public point (ck_point_by_type).
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        Assert.Equal(HttpStatusCode.OK,
            (await ChangeAsync(host, shop.Owner.Token, shop.Branch, "unpublish", "UPDATING_DETAILS")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await MoveFarAsync(host, shop)).StatusCode);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var events = (await EventsAsync(shop.BranchId)).Count;

        var response = await DecideAsync(host, moderator.Token, Locations, shop.BranchId,
            decision == "CLEAR" ? Clear() : Reject());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var flags = await FlagsAsync(shop.BranchId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal(("HIDDEN", decision == "CLEAR" ? TwoKilometresNorth : AtTheShop),
            (flags.Status, ((double, double))(flags.PublicLat!.Value, flags.PublicLon!.Value)));
        Assert.Equal(events, (await EventsAsync(shop.BranchId)).Count);
        Assert.Single(await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided"));
    }

    [Fact]
    public async Task Clearing_a_drafts_flag_keeps_its_point_and_lets_it_be_published()
    {
        await using var host = Host();
        var (owner, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await DecideAsync(host, moderator.Token, Locations, draftId, Clear("LOCATION_CONFIRMED"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var read = await ReadAsync(host, owner.Token, draftId);
        Assert.Null(ReviewReasonOf(read));
        Assert.Equal(TwoKilometresNorth, PointOf(read.GetProperty("publicLocation")));
        Assert.True((await FlagsAsync(draftId)).IsLocationClear);
        Assert.Empty(await EventsAsync(draftId));
        await AssertErrorsAsync(await PublishAsync(host, owner.Token, read), "business_not_verified",
            "public_phone_missing");
    }

    [Fact]
    public async Task Rejecting_a_drafts_flagged_point_removes_it_keeps_its_address_and_it_can_be_archived()
    {
        // Design §26.4: the owner must set a location again; the locality and pincode are the owner's address.
        await using var host = Host();
        var (owner, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await DecideAsync(host, moderator.Token, Locations, draftId, Reject("OTHER",
            "The pin is in a lake, not at the address."));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var flags = await FlagsAsync(draftId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal((null, null, null, null, null, Koramangala, "560034"), (flags.PublicLat, flags.PublicLon,
            flags.PublicAddressText, flags.LocationSource, (DateTime?)flags.ConfirmedAt, flags.LocalityId,
            flags.Pincode));
        var read = await ReadAsync(host, owner.Token, draftId);
        await AssertErrorsAsync(await PublishAsync(host, owner.Token, read), "business_not_verified",
            "public_phone_missing", "public_location_missing");
        // 0055: an archived shop may have no point (SM-04 "any → ARCHIVED").
        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(host, owner.Token, read, "archive", "OTHER"))
            .StatusCode);
    }

    [Theory]
    [InlineData("UPDATE provider.branches SET pending_public_point = 'SRID=4326;POINT(72.8777 19.076)' WHERE id = @id")]
    [InlineData("UPDATE provider.branches SET pending_locality_id = gen_random_uuid() WHERE id = @id")]
    public async Task Clearing_a_point_outside_bengaluru_or_in_a_locality_gone_is_refused(string change)
    {
        // S-13: CLEAR checks the region and the locality again, under the lock.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        await ExecuteAsync(change, shop.BranchId);
        var before = await FlagsAsync(shop.BranchId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await DecideAsync(host, moderator.Token, Locations, shop.BranchId, Clear());

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "coverage_outside_service_region");
        Assert.Equal(before, await FlagsAsync(shop.BranchId));
        Assert.Empty(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_CLEARED"));
    }

    [Fact]
    public async Task Marking_phones_as_checked_ends_only_the_flag()
    {
        // DEC-053 item 1: the phones stay public as they are; OWNERSHIP beside BRANCH_PHONES_CHANGED (S-16); no event.
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await VersionAsync(shop.BranchId);
        var events = (await EventsAsync(shop.BranchId)).Count;

        var response = await DecideAsync(host, moderator.Token, Contacts, shop.BranchId, PhonesChecked, version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(version + 1, (await ProviderApiTestHost.JsonAsync(response)).GetProperty("version").GetInt32());
        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal((null, null), (flags.ContactReason, (DateTime?)flags.ContactSince));
        Assert.Equal(Mobile, (await ReadAsync(host, shop.Owner.Token, shop.BranchId)).GetProperty("contacts")[0]
            .GetProperty("value").GetString());
        Assert.Equal(events, (await EventsAsync(shop.BranchId)).Count);
        Assert.Empty(await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided"));
        var audit = Assert.Single(await DecisionAuditsAsync(shop.BranchId, "BRANCH_CONTACT_REVIEW_CLEARED"));
        Assert.Equal(("OWNERSHIP", "PHONES_CONFIRMED", null,
            """{"count": 1, "status": "PUBLISHED", "flagReason": "PHONE_CHANGE_LIMIT", "movedMetres": null}"""),
            (audit.Category, audit.ReasonCode, audit.ReasonText, audit.Diff));
    }

    [Fact]
    public async Task The_refusals_come_in_order_and_change_nothing()
    {
        // F8: the key (400), If-Match (428), the body (400), then under the locks 404, 403 and 412.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await VersionAsync(shop.BranchId);
        var path = $"{Locations}/{shop.BranchId}/decision";
        var key = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        var ifMatch = new Dictionary<string, string> { ["If-Match"] = $"\"{version}\"" };

        await AssertProblemAsync(await host.SendAsync(HttpMethod.Post, path, moderator.Token, new { }, ifMatch),
            HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(await host.SendAsync(HttpMethod.Post, path, moderator.Token, new { }, key),
            HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Locations, shop.BranchId,
            new { decision = "REJECT", reasonCode = "OTHER" }, version), HttpStatusCode.BadRequest,
            "validation_failed");
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Locations, shop.BranchId, Clear(),
            version - 1), HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Locations, Guid.NewGuid(), Clear(), 1),
            HttpStatusCode.NotFound, "not_found");
        // DEC-053 item 1: the phone flag takes only CLEAR, checked before the branch is read.
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Contacts, shop.BranchId,
            new { decision = "REJECT", reasonCode = "PHONES_CONFIRMED", note = "Not the owner's phone." }, version),
            HttpStatusCode.BadRequest, "validation_failed");
        // Not flagged for phones: 404 before anything else is checked, even at a stale version.
        await AssertProblemAsync(await DecideAsync(host, moderator.Token, Contacts, shop.BranchId, PhonesChecked,
            version - 1), HttpStatusCode.NotFound, "not_found");

        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal(("MOVED_FAR", version), (flags.LocationReason, flags.Version));
        Assert.Empty(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_CLEARED"));
    }

    [Fact]
    public async Task An_archived_or_decided_branch_is_no_longer_flagged()
    {
        // F8: a second staff member, or an owner who archived, gets 404 ("already decided or changed").
        await using var host = Host();
        var decided = await WaitingShopAsync(host);
        var archived = await WaitingShopAsync(host);
        var steps = new VerificationSteps(host, Database);
        var first = await steps.StaffAsync();
        var second = await steps.StaffAsync();
        var version = await VersionAsync(decided.BranchId);
        Assert.Equal(HttpStatusCode.OK,
            (await DecideAsync(host, first.Token, Locations, decided.BranchId, Clear(), version)).StatusCode);
        var archivedVersion = await VersionAsync(archived.BranchId);
        await ExecuteAsync("UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now() WHERE id = @id",
            archived.BranchId);

        await AssertProblemAsync(await DecideAsync(host, second.Token, Locations, decided.BranchId, Clear(), version),
            HttpStatusCode.NotFound, "not_found");
        // A branch archived before slice 5 kept its flag; the decider reads only a live branch's business, so it
        // answers 404 and writes nothing.
        await AssertProblemAsync(await DecideAsync(host, second.Token, Locations, archived.BranchId, Clear(),
            archivedVersion + 1), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(archivedVersion + 1, await VersionAsync(archived.BranchId));
        Assert.Empty(await DecisionAuditsAsync(archived.BranchId, "BRANCH_LOCATION_CLEARED"));
    }

    [Fact]
    public async Task A_replay_of_the_same_key_answers_the_stored_decision()
    {
        // F9: the key only replays a stored 200; If-Match and the flag make the decision safe.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var headers = new Dictionary<string, string>
        {
            ["Idempotency-Key"] = Guid.NewGuid().ToString(),
            ["If-Match"] = $"\"{await VersionAsync(shop.BranchId)}\""
        };
        var path = $"{Locations}/{shop.BranchId}/decision";

        var first = await host.SendAsync(HttpMethod.Post, path, moderator.Token, Clear(), headers);
        var replay = await host.SendAsync(HttpMethod.Post, path, moderator.Token, Clear(), headers);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first.StatusCode, replay.StatusCode));
        var answer = await ProviderApiTestHost.JsonAsync(first);
        var replayed = await ProviderApiTestHost.JsonAsync(replay);
        Assert.Equal((answer.GetProperty("branchId").GetGuid(), answer.GetProperty("version").GetInt32()),
            (replayed.GetProperty("branchId").GetGuid(), replayed.GetProperty("version").GetInt32()));
        Assert.Single(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_CLEARED"));
    }

    [Fact]
    public async Task Staff_who_are_part_of_the_business_or_its_changes_cant_decide()
    {
        // S-14: a role on the business, a claim on it that waits, or authoring a change of the branch in 30 days.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        var steps = new VerificationSteps(host, Database);
        var withRole = await steps.StaffAsync();
        var claimant = await steps.StaffAsync();
        var locationAuthor = await steps.StaffAsync();
        var phoneAuthor = await steps.StaffAsync();
        var formerAuthor = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(withRole.UserId, shop.BusinessId);
        await steps.ExecuteAsync("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
            VALUES (@id, @businessId, @claimant, 'RECLAIM_UNMANAGED', 'OWNER', 'SUBMITTED');
            INSERT INTO provider.branch_location_changes (id, branch_id, location_source, actor_user_id)
            VALUES (@locationChange, @branchId, 'OWNER_GPS', @locationAuthor);
            INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id)
            VALUES (@phoneChange, @branchId, ARRAY['+919876543298'], @phoneAuthor);
            INSERT INTO provider.branch_location_changes (id, branch_id, location_source, actor_user_id, occurred_at)
            VALUES (@oldChange, @branchId, 'OWNER_GPS', @formerAuthor, now() - interval '31 days');
            """, new
        {
            id = Guid.CreateVersion7(), shop.BusinessId, claimant = claimant.UserId,
            locationChange = Guid.CreateVersion7(), oldChange = Guid.CreateVersion7(),
            phoneChange = Guid.CreateVersion7(), shop.BranchId, locationAuthor = locationAuthor.UserId,
            phoneAuthor = phoneAuthor.UserId, formerAuthor = formerAuthor.UserId
        });
        var version = await VersionAsync(shop.BranchId);

        foreach (var party in new[] { withRole, claimant, locationAuthor, phoneAuthor })
        {
            // 403 before 412: a stale version doesn't hide the conflict.
            await AssertProblemAsync(await DecideAsync(host, party.Token, Locations, shop.BranchId, Clear(),
                version - 1), HttpStatusCode.Forbidden, "conflict_of_interest");
            await AssertProblemAsync(await DecideAsync(host, party.Token, Contacts, shop.BranchId, PhonesChecked,
                version), HttpStatusCode.Forbidden, "conflict_of_interest");
        }

        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal(("MOVED_FAR", "PHONE_CHANGE_LIMIT", version),
            (flags.LocationReason, flags.ContactReason, flags.Version));
        Assert.Empty(await DecisionAuditsAsync(shop.BranchId, "BRANCH_CONTACT_REVIEW_CLEARED"));
        // An author outside the window, or of a decided claim, decides.
        await steps.ExecuteAsync("UPDATE provider.claims SET status = 'REJECTED' WHERE business_id = @BusinessId",
            new { shop.BusinessId });
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(host, formerAuthor.Token, Contacts, shop.BranchId,
            PhonesChecked, version)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(host, claimant.Token, Locations, shop.BranchId,
            Clear())).StatusCode);
    }

    private async Task<(double Lat, double Lon)> CentreAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(double, double)>("""
            SELECT ST_Y(center_generalized::geometry), ST_X(center_generalized::geometry)
            FROM provider.service_areas WHERE branch_id = @branchId AND kind = 'RADIUS'
            """, new { branchId });
    }
}
