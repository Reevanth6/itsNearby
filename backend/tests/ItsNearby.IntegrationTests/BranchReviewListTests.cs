using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 5: the two staff lists of flagged branches (design §31; architect F2, F6, F7; security S-15, S-17,
/// S-19; LOC-05.3).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchReviewListTests(PostgresFixture database) : BranchReviewTestBase(database)
{
    [Fact]
    public async Task Only_staff_with_a_verified_factor_reach_the_lists_and_the_decisions()
    {
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var steps = new VerificationSteps(host, Database);
        var customer = await host.SignInAsync();
        var unverified = await steps.StaffAsync(isVerified: false);
        (HttpMethod Method, string Path)[] routes =
        [
            (HttpMethod.Get, Locations),
            (HttpMethod.Get, Contacts),
            (HttpMethod.Get, $"{Locations}/{shop.BranchId}"),
            (HttpMethod.Get, $"{Contacts}/{shop.BranchId}"),
            (HttpMethod.Post, $"{Locations}/{shop.BranchId}/decision"),
            (HttpMethod.Post, $"{Contacts}/{shop.BranchId}/decision"),
        ];

        foreach (var (method, path) in routes)
        {
            var body = method == HttpMethod.Post ? Clear() : null;
            var headers = new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.NewGuid().ToString(), ["If-Match"] = "\"1\""
            };
            Assert.True(HttpStatusCode.Unauthorized ==
                (await host.Auth.SendSignedInAsync(method, path, null, body, headers)).StatusCode, $"guest: {path}");
            foreach (var (who, token) in new[]
                     {
                         ("customer", customer), ("unverified staff", unverified.Token),
                         ("the owner", shop.Owner.Token)
                     })
                Assert.True(HttpStatusCode.Forbidden ==
                    (await host.SendAsync(method, path, token, body, headers)).StatusCode, $"{who}: {path}");
        }

        Assert.Equal("MOVED_FAR", (await FlagsAsync(shop.BranchId)).LocationReason);
    }

    [Fact]
    public async Task A_waiting_move_shows_the_public_point_beside_the_proposed_one()
    {
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var response = await host.SendAsync(HttpMethod.Get, Locations, moderator.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var item = ItemOf((await AllItemsAsync(host, moderator.Token, Locations)).Items, shop.BranchId);
        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal((shop.BusinessId, "Meera Tailoring", "PUBLISHED", "STOREFRONT", flags.Version, "MOVED_FAR", 1991),
            (item.GetProperty("businessId").GetGuid(), item.GetProperty("branchName").GetString(),
                item.GetProperty("status").GetString(), item.GetProperty("locationType").GetString(),
                item.GetProperty("version").GetInt32(), item.GetProperty("reason").GetString(),
                item.GetProperty("distanceMetres").GetInt32()));
        Assert.Equal("Meera Tailoring Works", item.GetProperty("businessName").GetString());
        Assert.Equal(new DateTimeOffset(DateTime.SpecifyKind(flags.LocationSince!.Value, DateTimeKind.Utc)),
            item.GetProperty("flaggedSince").GetDateTimeOffset());
        Assert.Equal((AtTheShop, "Koramangala", "560034", "OWNER_GPS"), PointText(item.GetProperty("current")));
        Assert.Equal((TwoKilometresNorth, "Jayanagar", MovedPincode, "OWNER_GPS"),
            PointText(item.GetProperty("proposed")));
        Assert.Equal("1, 100 Feet Road", item.GetProperty("proposed").GetProperty("addressText").GetString());
        // F7: the owner's latest change first, with who made it.
        var latest = item.GetProperty("recentChanges")[0];
        Assert.Equal(("OWNER_GPS", 1991, "MOVED_FAR", "OWNER"), (latest.GetProperty("source").GetString(),
            latest.GetProperty("movedMetres").GetInt32(), latest.GetProperty("reason").GetString(),
            latest.GetProperty("actorRole").GetString()));
        Assert.Equal(item.GetProperty("recentChanges").GetArrayLength(),
            item.GetProperty("changesIn30Days").GetInt32());
    }

    [Fact]
    public async Task A_flagged_draft_shows_its_own_point_as_the_proposed_one()
    {
        await using var host = Host();
        var (_, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var item = ItemOf((await AllItemsAsync(host, moderator.Token, Locations)).Items, draftId);

        Assert.Equal(("DRAFT", "GPS_FAR_FROM_ADDRESS", JsonValueKind.Null, JsonValueKind.Null),
            (item.GetProperty("status").GetString(), item.GetProperty("reason").GetString(),
                item.GetProperty("current").ValueKind, item.GetProperty("distanceMetres").ValueKind));
        Assert.Equal((TwoKilometresNorth, "Koramangala", "560034", "OWNER_GPS"),
            PointText(item.GetProperty("proposed")));
    }

    [Fact]
    public async Task Archived_unflagged_and_service_area_branches_are_left_out()
    {
        await using var host = Host();
        var archived = await WaitingShopAsync(host);
        var cleared = await WaitingShopAsync(host);
        var archivedBusiness = await WaitingShopAsync(host);
        var serviceArea = await ReadyBranchAsync(host);
        // A branch archived before slice 5 kept its flags (0055 doesn't clear them): the lists' own filter leaves
        // it out, whatever it still holds.
        await FlagPhonesAsync(archived.BranchId, archived.Owner.UserId);
        await ExecuteAsync(
            "UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now() WHERE id = @id",
            archived.BranchId);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id",
            archivedBusiness.BusinessId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await DecideAsync(host, moderator.Token, Locations, cleared.BranchId, Clear())).StatusCode);
        await FlagPhonesAsync(archivedBusiness.BranchId, archivedBusiness.Owner.UserId);

        var locations = (await AllItemsAsync(host, moderator.Token, Locations)).Items;
        var contacts = (await AllItemsAsync(host, moderator.Token, Contacts)).Items;

        var listed = locations.Concat(contacts).Select(item => item.GetProperty("branchId").GetGuid()).ToHashSet();
        Assert.DoesNotContain(archived.BranchId, listed);
        Assert.DoesNotContain(cleared.BranchId, listed);
        Assert.DoesNotContain(archivedBusiness.BranchId, listed);
        Assert.DoesNotContain(serviceArea.BranchId, listed);
        Assert.DoesNotContain(locations, item => item.GetProperty("locationType").GetString() == "SERVICE_AREA_ONLY");
    }

    [Fact]
    public async Task A_page_holds_fifty_oldest_flag_first_and_the_cursor_brings_the_rest()
    {
        // F6: keyset on (location_review_since, id); the 51 rows flagged in 2000 come before every other.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var clones = (await connection.QueryAsync<Guid>("""
            INSERT INTO provider.branches
            SELECT (jsonb_populate_record(NULL::provider.branches, to_jsonb(branch) || jsonb_build_object(
              'id', gen_random_uuid(),
              'location_review_since', timestamptz '2000-01-01' + make_interval(mins => n)))).*
            FROM provider.branches branch, generate_series(1, 51) n
            WHERE branch.id = @branchId
            RETURNING id
            """, new { branchId = shop.BranchId })).ToHashSet();
        try
        {
            var first = await ProviderApiTestHost.JsonAsync(
                await host.SendAsync(HttpMethod.Get, Locations, moderator.Token));
            var firstItems = first.GetProperty("items").EnumerateArray().ToList();
            Assert.Equal(50, firstItems.Count);
            Assert.All(firstItems, item => Assert.Contains(item.GetProperty("branchId").GetGuid(), clones));
            var since = firstItems.Select(item => item.GetProperty("flaggedSince").GetDateTimeOffset()).ToList();
            Assert.Equal(since.Order(), since);
            var cursor = first.GetProperty("nextCursor").GetString();
            var second = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
                $"{Locations}?cursor={Uri.EscapeDataString(cursor!)}", moderator.Token));
            var rest = second.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("branchId")
                .GetGuid()).ToList();
            Assert.Contains(rest[0], clones);
            Assert.Equal(51, firstItems.Select(item => item.GetProperty("branchId").GetGuid()).Append(rest[0])
                .Distinct().Count());
            foreach (var list in new[] { Locations, Contacts })
                foreach (var bad in new[] { "nope", "1_2", $"{long.MaxValue}_{Guid.NewGuid()}" })
                    await AssertProblemAsync(await host.SendAsync(HttpMethod.Get,
                        $"{list}?cursor={Uri.EscapeDataString(bad)}", moderator.Token),
                        HttpStatusCode.BadRequest, "invalid_cursor");
        }
        finally
        {
            await connection.ExecuteAsync("DELETE FROM provider.branches WHERE id = ANY(@ids)",
                new { ids = clones.ToArray() });
        }
    }

    [Fact]
    public async Task A_phone_flag_shows_the_public_phones_and_who_changed_them()
    {
        // F7: OWNER, BRANCH_MANAGER of this branch, or NONE (a staff member, a former owner, anyone else).
        await using var host = Host();
        var shop = await PublishedShopAsync(host);
        var steps = new VerificationSteps(host, Database);
        var manager = await host.SignInAsUserAsync();
        var otherBranchManager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", shop.BusinessId.ToString(), shop.BranchId);
        await GrantAsync(otherBranchManager.UserId, "BRANCH_MANAGER", shop.BusinessId.ToString(), Guid.NewGuid());
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        foreach (var (author, minutesLater) in new[] { (manager.UserId, 3), (otherBranchManager.UserId, 2) })
            await steps.ExecuteAsync("""
                INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id, occurred_at)
                VALUES (@id, @branchId, ARRAY['+919876543297'], @author, now() + make_interval(mins => @minutesLater))
                """, new { id = Guid.CreateVersion7(), shop.BranchId, author, minutesLater });
        var moderator = await steps.StaffAsync();

        var item = ItemOf((await AllItemsAsync(host, moderator.Token, Contacts)).Items, shop.BranchId);

        Assert.Equal(("PHONE_CHANGE_LIMIT", 3), (item.GetProperty("reason").GetString(),
            item.GetProperty("changesIn30Days").GetInt32()));
        Assert.Equal([Mobile], item.GetProperty("phones").EnumerateArray().Select(phone => phone.GetString()));
        Assert.Equal(["BRANCH_MANAGER", "NONE", "OWNER"], item.GetProperty("recentChanges").EnumerateArray()
            .Select(change => change.GetProperty("actorRole").GetString()));
        Assert.Equal(["+919876543297"], item.GetProperty("recentChanges")[0].GetProperty("previousPhones")
            .EnumerateArray().Select(phone => phone.GetString()));
    }

    [Fact]
    public async Task Neither_list_says_where_a_service_area_branch_is()
    {
        // LOC-05.3, S-19: a service-area branch's phones may wait for staff, never its private address.
        await using var host = Host();
        var serviceArea = await ReadyBranchAsync(host);
        await FlagPhonesAsync(serviceArea.BranchId, serviceArea.Owner.UserId);
        var waiting = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        var contacts = (await AllItemsAsync(host, moderator.Token, Contacts)).Items;
        var locations = (await AllItemsAsync(host, moderator.Token, Locations)).Items;

        var item = ItemOf(contacts, serviceArea.BranchId);
        Assert.Equal("SERVICE_AREA_ONLY", item.GetProperty("locationType").GetString());
        string[] whereKeys = ["lat", "lon", "addressText", "pincode", "current", "proposed", "privateAddress",
            "line1", "line2", "landmark", "distanceMetres", "localityName"];
        Assert.Empty(JsonScan.KeysOf(item).Intersect(whereKeys));
        string[] privateText = ["4, 2nd Cross", "Koramangala 4th Block", "Near the temple", "560034", "Koramangala"];
        Assert.DoesNotContain(JsonScan.StringValuesOf(item), value => privateText.Any(value.Contains));
        Assert.DoesNotContain(locations,
            location => location.GetProperty("branchId").GetGuid() == serviceArea.BranchId);
        // Every key of both lists is one the design names: nothing private slips in by a new column.
        string[] allowed = ["branchId", "branchName", "businessId", "businessName", "status", "locationType",
            "version", "reason", "flaggedSince", "current", "proposed", "distanceMetres", "changesIn30Days",
            "recentChanges", "lat", "lon", "addressText", "localityName", "pincode", "source", "accuracyM",
            "occurredAt", "movedMetres", "actorRole", "phones", "previousPhones"];
        Assert.Empty(JsonScan.KeysOf(ItemOf(locations, waiting.BranchId)).Concat(JsonScan.KeysOf(item))
            .Except(allowed));
    }

    [Fact]
    public async Task One_flagged_branch_reads_exactly_as_its_list_item()
    {
        // The console's detail view: the list's query filtered by id, so the two shapes can't drift. Another
        // flagged branch on both lists, so the read must pick this one.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var other = await WaitingShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        await FlagPhonesAsync(other.BranchId, other.Owner.UserId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();

        foreach (var list in new[] { Locations, Contacts })
        {
            var response = await host.SendAsync(HttpMethod.Get, $"{list}/{shop.BranchId}", moderator.Token);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var listed = ItemOf((await AllItemsAsync(host, moderator.Token, list)).Items, shop.BranchId);
            Assert.Equal(listed.GetRawText(), (await ProviderApiTestHost.JsonAsync(response)).GetRawText());
        }
    }

    [Fact]
    public async Task A_branch_not_in_a_list_now_is_not_found_there()
    {
        // Unknown, archived, decided, or service-area-only (on the location list; its phones may still wait).
        await using var host = Host();
        var archived = await WaitingShopAsync(host);
        var decided = await WaitingShopAsync(host);
        var serviceArea = await ReadyBranchAsync(host);
        await FlagPhonesAsync(serviceArea.BranchId, serviceArea.Owner.UserId);
        await ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id", archived.BranchId);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        Assert.Equal(HttpStatusCode.OK,
            (await DecideAsync(host, moderator.Token, Locations, decided.BranchId, Clear())).StatusCode);

        foreach (var path in new[]
                 {
                     $"{Locations}/{Guid.NewGuid()}", $"{Contacts}/{Guid.NewGuid()}",
                     $"{Locations}/{archived.BranchId}", $"{Locations}/{decided.BranchId}",
                     $"{Contacts}/{decided.BranchId}", $"{Locations}/{serviceArea.BranchId}"
                 })
            await AssertProblemAsync(await host.SendAsync(HttpMethod.Get, path, moderator.Token),
                HttpStatusCode.NotFound, "not_found");
        Assert.Equal(HttpStatusCode.OK, (await host.SendAsync(HttpMethod.Get,
            $"{Contacts}/{serviceArea.BranchId}", moderator.Token)).StatusCode);
    }

    private static ((double, double), string?, string?, string?) PointText(JsonElement point) =>
        ((point.GetProperty("lat").GetDouble(), point.GetProperty("lon").GetDouble()),
            point.GetProperty("localityName").GetString(), point.GetProperty("pincode").GetString(),
            point.GetProperty("source").GetString());
}
