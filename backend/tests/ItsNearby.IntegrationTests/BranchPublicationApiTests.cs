using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4a: publishing a branch (API-40.13, SM-04; design §16.2, DEC-051): the owner's action, every check
/// listed at once, the business published with its first branch, and who may not.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchPublicationApiTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    [Fact]
    public async Task The_owner_publishes_a_ready_branch_and_its_draft_business_with_it()
    {
        // v_public_branches needs both published: the first branch publishes a DRAFT business.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await PublishAsync(host, ready.Owner.Token, ready.Branch);
        var answer = await ProviderApiTestHost.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var version = ready.Branch.GetProperty("version").GetInt32() + 1;
        var branch = answer.GetProperty("branch");
        Assert.Equal(("PUBLISHED", version, $"\"{version}\""), (branch.GetProperty("status").GetString(),
            branch.GetProperty("version").GetInt32(), response.Headers.ETag?.Tag));
        Assert.Equal(["branch", "warnings"], answer.EnumerateObject().Select(property => property.Name));
        var warning = Assert.Single(answer.GetProperty("warnings").EnumerateArray());
        Assert.Equal(("hours", "hours_missing"), (warning.GetProperty("field").GetString(),
            warning.GetProperty("code").GetString()));
        Assert.Equal("PUBLISHED", await ScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @id", ready.BusinessId));
        Assert.True(await ScalarAsync<bool>(
            "SELECT published_at IS NOT NULL FROM provider.branches WHERE id = @id", ready.BranchId));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.v_public_branches WHERE branch_id = @id", ready.BranchId));
        var audit = Assert.Single(await AuditsAsync(ready.BranchId));
        Assert.Equal(new StatusAudit("BRANCH_PUBLISHED", "GENERAL", "BRANCH", ready.BranchId, ready.BusinessId,
            """{"to": "PUBLISHED", "from": "DRAFT", "reasonCode": null}"""), audit);
        var sent = Assert.Single(await EventsAsync(ready.BranchId));
        Assert.Equal((ready.BranchId, ready.BusinessId, "PUBLISHED", version),
            (sent.BranchId, sent.BusinessId, sent.Status, sent.SourceVersion));
        Assert.Equal(["status"], sent.ChangedFields);
    }

    [Fact]
    public async Task Publishing_a_published_branch_changes_nothing_and_hours_clear_the_warning()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        await ExecuteAsync("""
            INSERT INTO provider.branch_hours (id, branch_id, day_of_week, opens_at, closes_at)
            VALUES (gen_random_uuid(), @id, 1, '09:00', '18:00')
            """, published.BranchId);

        var response = await PublishAsync(host, published.Owner.Token, published.Branch);
        var answer = await ProviderApiTestHost.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(published.Branch.GetProperty("version").GetInt32(),
            answer.GetProperty("branch").GetProperty("version").GetInt32());
        Assert.Empty(answer.GetProperty("warnings").EnumerateArray());
        Assert.Single(await AuditsAsync(published.BranchId));
        Assert.Single(await EventsAsync(published.BranchId));
    }

    [Fact]
    public async Task A_second_branch_of_a_published_business_publishes_on_its_own()
    {
        await using var host = Host();
        var first = await PublishedBranchAsync(host);
        var second = await CreatedAsync(await host.PostAsync(Branches, first.Owner.Token,
            ServiceArea(first.BusinessId.ToString(), Home())));
        var secondId = second.GetProperty("id").GetGuid();
        await SetAsync(host, first.Owner.Token, second, Areas(Radius(2)));
        await PutOkAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, secondId), "contacts",
            PhoneContacts("+919876543211"));

        const string BusinessVersion = "SELECT version FROM provider.businesses WHERE id = @id";
        var businessVersion = await ScalarAsync<int>(BusinessVersion, first.BusinessId);

        var response = await PublishAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, secondId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The business is written only while it is a DRAFT, so its version doesn't move again.
        Assert.Equal(businessVersion, await ScalarAsync<int>(BusinessVersion, first.BusinessId));
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.v_public_branches WHERE business_id = @id", first.BusinessId));
    }

    [Fact]
    public async Task Every_failing_check_is_listed_and_nothing_changes()
    {
        // API-40.13, 03 §4.2: the draft's creator may act for an unverified business with no owner (design §16.2),
        // and is told everything to fix at once.
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator, ServiceArea(businessId, Home())));

        var response = await PublishAsync(host, creator, branch);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("The branch can't be published yet. Fix the items listed and publish again.",
            problem.GetProperty("detail").GetString());
        Assert.Equal([("business", "business_not_verified"), ("contacts", "public_phone_missing"),
            ("serviceAreas", "service_area_missing")], problem.GetProperty("errors").EnumerateArray()
            .Select(error => (error.GetProperty("field").GetString(), error.GetProperty("code").GetString())));
        var read = await ReadAsync(host, creator, branch.GetProperty("id").GetGuid());
        Assert.Equal(("DRAFT", branch.GetProperty("version").GetInt32()), (read.GetProperty("status").GetString(),
            read.GetProperty("version").GetInt32()));
        Assert.Empty(await AuditsAsync(branch.GetProperty("id").GetGuid()));
        Assert.Empty(await EventsAsync(branch.GetProperty("id").GetGuid()));
        Assert.Equal("DRAFT", await ScalarAsync<string>(
            "SELECT publication_status FROM provider.businesses WHERE id = @id", Guid.Parse(businessId)));
    }

    [Theory]
    [InlineData("UPDATE provider.businesses SET publication_status = 'HIDDEN' WHERE id = @id", true,
        "business_not_publishable")]
    [InlineData("UPDATE provider.businesses SET operational_status = 'SUSPENDED' WHERE id = @id", true,
        "business_not_publishable")]
    [InlineData("UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id", true,
        "business_not_verified")]
    [InlineData("UPDATE provider.branches SET status = 'SUSPENDED' WHERE id = @id", false, "branch_not_publishable")]
    [InlineData("DELETE FROM provider.service_areas WHERE branch_id = @id", false, "service_area_missing")]
    [InlineData("UPDATE provider.branch_contacts SET is_public = false WHERE branch_id = @id", false,
        "public_phone_missing")]
    public async Task Each_check_is_made_under_the_locks(string change, bool onTheBusiness, string code)
    {
        // States staff or other stories set: suspension, a revoked verification, a location under review (§5).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync(change, onTheBusiness ? ready.BusinessId : ready.BranchId);
        // A branch row's own UPDATE moves its version (touch_row), so read it again.
        var current = await ReadAsync(host, ready.Owner.Token, ready.BranchId);

        await AssertErrorsAsync(await PublishAsync(host, ready.Owner.Token, current), code);
    }

    [Fact]
    public async Task A_location_under_review_is_checked_under_the_locks()
    {
        // Design §5: a shop's flagged point keeps its branch unpublished. A service-area branch can't be flagged
        // (0055, security S-18), so a hybrid's is set here as staff tools would find it.
        await using var host = Host();
        Geocoder.Answer = AtTheShop;
        var ready = await ReadyBranchAsync(host, businessId => Hybrid(businessId, Gps(AtTheShop)));
        await ExecuteAsync("""
            UPDATE provider.branches SET location_review_reason = 'CHANGE_LIMIT', location_review_since = now()
            WHERE id = @id
            """, ready.BranchId);

        await AssertErrorsAsync(await PublishAsync(host, ready.Owner.Token,
            await ReadAsync(host, ready.Owner.Token, ready.BranchId)), "location_under_review");
    }

    [Fact]
    public async Task A_shop_with_no_public_point_cant_publish()
    {
        // Design §13: a draft shop whose point waits for staff keeps it in pending_*, so it has no public point.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        await ExecuteAsync("UPDATE provider.branches SET public_point = NULL WHERE id = @id",
            branch.GetProperty("id").GetGuid());

        await AssertErrorsAsync(await PublishAsync(host, owner, await ReadAsync(host, owner,
            branch.GetProperty("id").GetGuid())), "business_not_verified",
            "public_phone_missing", "public_location_missing");
    }

    [Fact]
    public async Task Only_the_owner_publishes_hides_or_archives_and_others_learn_nothing_more()
    {
        // ID-03.1, API-04.2: the branch's manager knows it exists, so 403; anyone else 404, for any body.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        var stranger = await host.SignInAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        foreach (var (token, status) in new[]
                 {
                     (manager.Token, HttpStatusCode.Forbidden), (stranger, HttpStatusCode.NotFound),
                     (ready.Creator, HttpStatusCode.NotFound)
                 })
        {
            var code = status == HttpStatusCode.Forbidden ? "forbidden" : "not_found";
            await AssertProblemAsync(await PublishAsync(host, token, ready.Branch), status, code);
            await AssertProblemAsync(await ChangeAsync(host, token, ready.Branch, "unpublish", "nonsense"), status,
                code);
            await AssertProblemAsync(await ChangeAsync(host, token, ready.Branch, "archive", null), status, code);
        }

        var read = await ReadAsync(host, ready.Owner.Token, ready.BranchId);
        Assert.Equal(("DRAFT", ready.Branch.GetProperty("version").GetInt32()),
            (read.GetProperty("status").GetString(), read.GetProperty("version").GetInt32()));
        Assert.Equal(Koramangala, read.GetProperty("localityId").GetString());
    }

    [Fact]
    public async Task A_missing_or_stale_version_or_key_changes_nothing()
    {
        // API-01.3: 428 and 412; API-03: publish is Idem.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var path = $"{Branches}/{ready.BranchId}";
        var key = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        var ifMatch = new Dictionary<string, string>
        {
            ["If-Match"] = $"\"{ready.Branch.GetProperty("version").GetInt32()}\""
        };

        var publishWithoutVersion = await host.SendAsync(HttpMethod.Post, $"{path}/publish", ready.Owner.Token,
            null, key);
        var publishWithoutKey = await host.SendAsync(HttpMethod.Post, $"{path}/publish", ready.Owner.Token, null,
            ifMatch);
        var unpublishWithoutVersion = await host.SendAsync(HttpMethod.Post, $"{path}/unpublish", ready.Owner.Token,
            new { reason = "OTHER" });
        var archiveWithoutVersion = await host.SendAsync(HttpMethod.Post, $"{path}/archive", ready.Owner.Token,
            new { reason = "OTHER" });
        await PutOkAsync(host, ready.Owner.Token, ready.Branch, "contacts", PhoneContacts("+919876543211"));
        var stalePublish = await PublishAsync(host, ready.Owner.Token, ready.Branch);
        var staleArchive = await ChangeAsync(host, ready.Owner.Token, ready.Branch, "archive", "OTHER");
        var staleUnpublish = await ChangeAsync(host, ready.Owner.Token, ready.Branch, "unpublish", "OTHER");

        await AssertProblemAsync(publishWithoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.Equal(HttpStatusCode.BadRequest, publishWithoutKey.StatusCode);
        await AssertProblemAsync(unpublishWithoutVersion, HttpStatusCode.PreconditionRequired,
            "precondition_required");
        await AssertProblemAsync(archiveWithoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(stalePublish, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(staleArchive, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(staleUnpublish, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal("DRAFT", (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("status")
            .GetString());
        Assert.Empty(await AuditsAsync(ready.BranchId));
    }
}
