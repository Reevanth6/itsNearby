using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 5, the owner's side of a flag (design §31; architect F1, F3, F10, F11; security S-13, S-15, S-18):
/// what waits for staff, what stays public meanwhile, every writer of the review columns, and the events that tell
/// the business's owners.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchLocationWaitTests(PostgresFixture database) : BranchReviewTestBase(database)
{
    [Fact]
    public async Task A_published_shop_moved_far_waits_with_its_locality_and_pincode_in_one_update()
    {
        // S-13, F4: nothing public moves until staff look; F11: one UPDATE, so the version moves by exactly 1.
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        var before = await FlagsAsync(shop.BranchId);

        var moved = await ProviderApiTestHost.JsonAsync(await MoveFarAsync(host, shop));

        var after = await FlagsAsync(shop.BranchId);
        Assert.Equal(before.Version + 1, after.Version);
        Assert.Equal(before.Version + 1, moved.GetProperty("version").GetInt32());
        Assert.Equal(("MOVED_FAR", AtTheShop, Koramangala, "560034", "12, 80 Feet Road"),
            (after.LocationReason, ((double, double))(after.PublicLat!.Value, after.PublicLon!.Value),
                after.LocalityId, after.Pincode, after.PublicAddressText));
        Assert.Equal((true, Jayanagar, MovedPincode, "OWNER_GPS", "1, 100 Feet Road"),
            (after.HasPendingPoint, after.PendingLocalityId, after.PendingPincode, after.PendingSource,
                after.PendingAddressText));
        Assert.NotNull(after.LocationSince);
        // F10: the owner's read shows what waits, its locality, pincode and source, beside the public fields.
        var pending = moved.GetProperty("locationReview").GetProperty("pending");
        Assert.Equal((TwoKilometresNorth, Jayanagar, MovedPincode, "OWNER_GPS"), (PointOf(pending),
            pending.GetProperty("localityId").GetString(), pending.GetProperty("pincode").GetString(),
            pending.GetProperty("source").GetString()));
        Assert.Equal((Koramangala, "560034"),
            (moved.GetProperty("localityId").GetString(), moved.GetProperty("pincode").GetString()));
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT count(*) FROM provider.v_public_branches
            WHERE branch_id = @id AND locality_id = '0193a000-0000-7000-8000-000000000002'
              AND ST_Y(public_point::geometry) = 12.9355
            """, shop.BranchId));
        // Nothing public changed, so Search and the web hear nothing; the owners hear of the flag (S-15).
        Assert.DoesNotContain(await EventsAsync(shop.BranchId), change => change.ChangedFields.Length > 0
            && change.SourceVersion == after.Version);
        Assert.Equal(
            [$$"""{"reason": "MOVED_FAR", "branchId": "{{shop.BranchId}}", "businessId": "{{shop.BusinessId}}"}"""],
            await PayloadsAsync(shop.BranchId, "BranchLocationFlagged"));
    }

    [Fact]
    public async Task A_hidden_shop_moved_far_waits_too_so_unpublishing_cant_skip_the_check()
    {
        // Architect F1: unpublish, move far, publish again was a way round S-1.
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        Assert.Equal(HttpStatusCode.OK,
            (await ChangeAsync(host, shop.Owner.Token, shop.Branch, "unpublish", "UPDATING_DETAILS")).StatusCode);

        var moved = await ProviderApiTestHost.JsonAsync(await MoveFarAsync(host, shop));
        var publish = await PublishAsync(host, shop.Owner.Token, moved);

        Assert.Equal("MOVED_FAR", ReviewReasonOf(moved));
        Assert.Equal(AtTheShop, PointOf(moved.GetProperty("publicLocation")));
        await AssertErrorsAsync(publish, "location_under_review");
        Assert.Equal("HIDDEN", (await FlagsAsync(shop.BranchId)).Status);
    }

    [Fact]
    public async Task A_suspended_shop_moved_far_waits_too()
    {
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        await ExecuteAsync("UPDATE provider.branches SET status = 'SUSPENDED' WHERE id = @id", shop.BranchId);

        var moved = await ProviderApiTestHost.JsonAsync(await MoveFarAsync(host, shop));

        Assert.Equal("MOVED_FAR", ReviewReasonOf(moved));
        Assert.True((await FlagsAsync(shop.BranchId)).HasPendingPoint);
    }

    [Fact]
    public async Task While_a_point_waits_a_name_patch_keeps_it_and_a_new_locality_alone_is_refused()
    {
        // F10: a patch's defaults come from the public row, so only a new publicLocation replaces what waits.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var waiting = await FlagsAsync(shop.BranchId);

        var renamed = await PatchedAsync(host, shop.Owner.Token, shop.Branch, new { name = "Meera Tailors" });
        var localityOnly = await PatchAsync(host, shop.Owner.Token, renamed, new { localityId = Jayanagar });
        var pincodeOnly = await PatchAsync(host, shop.Owner.Token, renamed, new { pincode = MovedPincode });

        await AssertProblemAsync(localityOnly, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(pincodeOnly, HttpStatusCode.BadRequest, "validation_failed");
        var after = await FlagsAsync(shop.BranchId);
        Assert.Equal(waiting with { Version = waiting.Version + 1 }, after);
        Assert.Equal("Meera Tailors", renamed.GetProperty("name").GetString());
        Assert.Equal(Jayanagar,
            renamed.GetProperty("locationReview").GetProperty("pending").GetProperty("localityId").GetString());
    }

    [Fact]
    public async Task A_patch_back_near_the_public_point_ends_the_flag_and_every_pending_column()
    {
        // S-13, F3 (WritePublicSql): the owner's own patch that needs no check ends their flag.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        Geocoder.Answer = AtTheShop;

        var back = await PatchedAsync(host, shop.Owner.Token, shop.Branch, new
        {
            publicLocation = Gps((12.9356, 77.6249), addressText: "12, 80 Feet Road"),
            localityId = Koramangala,
            pincode = "560034"
        });

        Assert.Null(ReviewReasonOf(back));
        var flags = await FlagsAsync(shop.BranchId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal((12.9356, 77.6249), ((double, double))(flags.PublicLat!.Value, flags.PublicLon!.Value));
    }

    [Fact]
    public async Task A_flag_raised_again_keeps_its_place_in_the_staff_list()
    {
        // Design §26.2: *_since = coalesce(*_since, now) on WritePendingSql and on a draft's WritePublicSql.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var (draftOwner, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();
        var longAgo = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE provider.branches SET location_review_since = @longAgo WHERE id = ANY(@ids)",
                new { longAgo, ids = new[] { shop.BranchId, draftId } });

        Geocoder.Answer = (12.9600, 77.6248);
        var again = await PatchedAsync(host, shop.Owner.Token, await ReadAsync(host, shop.Owner.Token, shop.BranchId),
            new { publicLocation = Gps((12.9600, 77.6248), addressText: "3, 100 Feet Road") });
        Geocoder.Answer = AtTheShop;
        var draftAgain = await PatchedAsync(host, draftOwner.Token, await ReadAsync(host, draftOwner.Token, draftId),
            new { publicLocation = Gps((12.9600, 77.6248)) });

        Assert.Equal("MOVED_FAR", ReviewReasonOf(again));
        Assert.Equal("GPS_FAR_FROM_ADDRESS", ReviewReasonOf(draftAgain));
        Assert.Equal(longAgo, (await FlagsAsync(shop.BranchId)).LocationSince);
        Assert.Equal(longAgo, (await FlagsAsync(draftId)).LocationSince);
        Assert.Equal(2, (await PayloadsAsync(shop.BranchId, "BranchLocationFlagged")).Count);
    }

    [Fact]
    public async Task A_drafts_flag_is_set_with_its_time_and_announced()
    {
        await using var host = Host();
        var (_, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();

        var flags = await FlagsAsync(draftId);

        Assert.Equal(("GPS_FAR_FROM_ADDRESS", false), (flags.LocationReason, flags.HasPendingPoint));
        Assert.NotNull(flags.LocationSince);
        Assert.Single(await PayloadsAsync(draftId, "BranchLocationFlagged"));
    }

    [Fact]
    public async Task Every_phone_change_is_announced_and_the_flag_keeps_its_first_time()
    {
        // DEC-053 item 5 (S-15): counts only, never a number; F3 (TouchAsync): contact_review_since.
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        var branch = shop.Branch;
        DateTime? flaggedAt = null;
        for (var change = 1; change <= 5; change++)
        {
            await PutOkAsync(host, shop.Owner.Token, branch, "contacts", PhoneContacts($"+91987654330{change}"));
            branch = await ReadAsync(host, shop.Owner.Token, shop.BranchId);
            var flags = await FlagsAsync(shop.BranchId);
            Assert.Equal(change >= 4 ? "PHONE_CHANGE_LIMIT" : null, flags.ContactReason);
            Assert.Equal(change >= 4, flags.ContactSince is not null);
            flaggedAt ??= flags.ContactSince;
            Assert.Equal(flaggedAt, flags.ContactSince);
        }

        var payloads = await PayloadsAsync(shop.BranchId, "BranchPhonesChanged");
        Assert.Equal(5, payloads.Count);
        Assert.Equal($$"""{"branchId": "{{shop.BranchId}}", "isFlagged": true, "businessId": "{{shop.BusinessId}}"""
                     + "\", \"phonesAfter\": 1, \"phonesBefore\": 1}", payloads[^1]);
        Assert.Contains("\"isFlagged\": false", payloads[0]);
        Assert.DoesNotContain(payloads, payload => payload.Contains("9876"));
    }

    [Fact]
    public async Task A_first_phone_or_an_unverified_business_announces_nothing()
    {
        // DEC-050: only a verified business's replacement of numbers it had is a phone change.
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner.Token);
        Geocoder.Answer = AtTheShop;
        var draft = await CreatedAsync(await host.PostAsync(Branches, owner.Token,
            Storefront(businessId, Gps(AtTheShop))));
        await PutOkAsync(host, owner.Token, draft, "contacts", PhoneContacts());
        await PutOkAsync(host, owner.Token, await ReadAsync(host, owner.Token, draft.GetProperty("id").GetGuid()),
            "contacts", PhoneContacts("+919876543302"));

        Assert.Empty(await PayloadsAsync(shop.BranchId, "BranchPhonesChanged"));
        Assert.Empty(await PayloadsAsync(draft.GetProperty("id").GetGuid(), "BranchPhonesChanged"));
    }

    [Fact]
    public async Task Archiving_a_flagged_branch_ends_both_flags_and_drops_what_waited()
    {
        // F3: archive clears both flags and the waiting columns, so the staff lists and their indexes agree.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        var current = await ReadAsync(host, shop.Owner.Token, shop.BranchId);

        var archived = await ChangeAsync(host, shop.Owner.Token, current, "archive", "MOVED");

        Assert.Equal(HttpStatusCode.NoContent, archived.StatusCode);
        var flags = await FlagsAsync(shop.BranchId);
        Assert.True(flags.IsLocationClear);
        Assert.Equal(("ARCHIVED", null, null, AtTheShop), (flags.Status, flags.ContactReason,
            (DateTime?)flags.ContactSince, ((double, double))(flags.PublicLat!.Value, flags.PublicLon!.Value)));
    }

    [Fact]
    public async Task The_schema_keeps_the_waiting_columns_together_and_a_service_area_branch_unflagged()
    {
        // 0055 (F2, S-13, S-18): each reason with its time, the pending columns all or none, no SAO location flag.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var serviceArea = await ReadyBranchAsync(host);
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        foreach (var (sql, constraint) in new[]
                 {
                     ("UPDATE provider.branches SET pending_pincode = NULL WHERE id = @shop",
                         "ck_branches_pending_together"),
                     ("UPDATE provider.branches SET location_review_since = NULL WHERE id = @shop",
                         "ck_branches_location_review_since"),
                     ("UPDATE provider.branches SET contact_review_reason = 'PHONE_CHANGE_LIMIT' WHERE id = @shop",
                         "ck_branches_contact_review_since"),
                     ("UPDATE provider.branches SET pending_pincode = '400001' WHERE id = @shop",
                         "ck_branches_pending_pincode"),
                     ("""
                      UPDATE provider.branches SET location_review_reason = 'CHANGE_LIMIT',
                        location_review_since = now() WHERE id = @serviceArea
                      """, "ck_branches_service_area_no_pending"),
                     ("UPDATE provider.branches SET status = 'HIDDEN', public_point = NULL WHERE id = @shop",
                         "ck_point_by_type")
                 })
        {
            var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync(sql,
                new { shop = shop.BranchId, serviceArea = serviceArea.BranchId }));
            Assert.Equal(constraint, refused.ConstraintName);
        }
    }

    [Fact]
    public async Task The_migration_moved_the_staff_lists_to_their_own_time()
    {
        // F12: the (since, id) indexes replace 0051's and 0052's (updated_at, id) ones.
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var indexes = (await connection.QueryAsync<string>("""
            SELECT indexname FROM pg_indexes
            WHERE schemaname = 'provider' AND tablename = 'branches' AND indexname LIKE 'ix_branches_%_review%'
            ORDER BY indexname
            """)).ToList();

        Assert.Equal(["ix_branches_contact_review_since", "ix_branches_location_review_since"], indexes);
    }
}
