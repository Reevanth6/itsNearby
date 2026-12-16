using System.Net;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 1: who may add and edit branches (03 §4.5, API-04.2, PROV-04.2; security review ST-051 S-5), and the
/// races the business and branch locks close (CS-48).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchAccessApiTests(PostgresFixture database) : BranchApiTestBase(database)
{
    [Fact]
    public async Task A_business_stops_at_its_branch_limit_and_archived_branches_dont_count()
    {
        // PROV-04.2 (OD-12), set to 2 here.
        await using var host = Host(new Dictionary<string, string?> { ["ShopLocation:MaxBranchesPerBusiness"] = "2" });
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var first = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        var third = await host.PostAsync(Branches, owner, ServiceArea(businessId, Home()));
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id",
                new { id = first.GetProperty("id").GetGuid() });
        var afterArchive = await host.PostAsync(Branches, owner, ServiceArea(businessId, Home()));

        await AssertProblemAsync(third, HttpStatusCode.UnprocessableEntity, "branch_limit_reached");
        await CreatedAsync(afterArchive);
    }

    [Fact]
    public async Task Two_creates_at_the_limit_add_only_one_branch()
    {
        // CS-48: the business row is locked before the count, so both can't pass it.
        await using var host = Host(new Dictionary<string, string?> { ["ShopLocation:MaxBranchesPerBusiness"] = "1" });
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);

        var answers = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => host.PostAsync(Branches, owner, ServiceArea(businessId, Home()))));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, answers.Count(answer => answer.StatusCode == HttpStatusCode.UnprocessableEntity));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branches WHERE business_id = @businessId::uuid", new { businessId }));
    }

    [Fact]
    public async Task Two_patches_at_one_version_change_the_branch_once()
    {
        // CS-48: the branch row is locked before its version is compared, so the slower patch sees the new version.
        // The test holds the business row so all four patches wait at the same point and then go together.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @businessId::uuid FOR UPDATE",
            new { businessId }, holding);

        var patches = Enumerable.Range(0, 4).Select(attempt =>
            PatchAsync(host, owner, branch, new { publicLocation = Gps(AtTheShop, 10 + attempt) })).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 4));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(patches);

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, answers.Count(answer => answer.StatusCode == HttpStatusCode.PreconditionFailed));
        Assert.Single(await ChangesAsync(branch.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task A_claim_approved_while_a_creators_patch_waits_ends_that_patch()
    {
        // Architect review ST-051 §11, CS-47: the patch holds the business FOR SHARE, so a claim decision's UPDATE
        // and the patch take turns; the patch that waited sees the new OWNER and answers 404.
        await using var host = Host();
        var creator = await host.SignInAsync();
        var claimant = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator, ServiceArea(businessId, Home())));
        await using var decision = await Database.DataSource.OpenConnectionAsync();
        await using var deciding = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync(
            "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @businessId::uuid",
            new { businessId }, deciding);
        await GrantInAsync(decision, deciding, claimant.UserId, businessId);

        var patch = PatchAsync(host, creator, branch, new { name = "Ravi Plumbers" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, decision.ProcessID));
        await deciding.CommitAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await patch).StatusCode);
    }

    [Fact]
    public async Task A_claim_approved_while_a_creators_create_waits_ends_that_create()
    {
        // The create's first check passes unlocked; the check on the locked business sees the new OWNER.
        await using var host = Host();
        var creator = await host.SignInAsync();
        var claimant = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator);
        await using var decision = await Database.DataSource.OpenConnectionAsync();
        await using var deciding = await decision.BeginTransactionAsync();
        await decision.ExecuteAsync(
            "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @businessId::uuid",
            new { businessId }, deciding);
        await GrantInAsync(decision, deciding, claimant.UserId, businessId);

        var create = host.PostAsync(Branches, creator, ServiceArea(businessId, Home()));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, decision.ProcessID));
        await deciding.CommitAsync();

        await AssertProblemAsync(await create, HttpStatusCode.NotFound, "not_found");
    }

    [Theory]
    [InlineData("provider.businesses", true)]
    [InlineData("provider.branches", false)]
    public async Task A_business_or_branch_archived_while_a_patch_waits_ends_that_patch(string table,
        bool isBusiness)
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        await using var archiver = await Database.DataSource.OpenConnectionAsync();
        await using var archiving = await archiver.BeginTransactionAsync();
        // The business row is updated either way, so the patch waits on it, then reads the archived row.
        await archiver.ExecuteAsync(
            "UPDATE provider.businesses SET updated_at = now() WHERE id = @businessId::uuid", new { businessId },
            archiving);
        await archiver.ExecuteAsync($"UPDATE {table} SET archived_at = now() WHERE id = @id::uuid",
            new { id = isBusiness ? businessId : branch.GetProperty("id").GetString() }, archiving);

        var patch = PatchAsync(host, owner, branch, new { name = "Ravi Plumbers" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, archiver.ProcessID));
        await archiving.CommitAsync();

        await AssertProblemAsync(await patch, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_strangers_bad_request_is_not_found_and_reaches_no_geocoder()
    {
        // Architect review ST-051 §11, API-04.2: permission comes before validation and the geocoder, so a 400 never
        // tells a stranger the branch or business exists.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        Geocoder.Texts.Clear();

        var badPatch = await PatchAsync(host, stranger, branch, new { name = "M", locationType = "HYBRID" });
        var geocodingPatch = await PatchAsync(host, stranger, branch, new { publicLocation = AddressOnly() });
        var badCreate = await host.PostAsync(Branches, stranger, new { businessId, name = "M" });
        var geocodingCreate = await host.PostAsync(Branches, stranger, Storefront(businessId, AddressOnly()));

        foreach (var answer in new[] { badPatch, geocodingPatch, badCreate, geocodingCreate })
            await AssertProblemAsync(answer, HttpStatusCode.NotFound, "not_found");
        Assert.Empty(Geocoder.Texts);
    }

    [Fact]
    public async Task Someone_elses_business_or_branch_is_not_found()
    {
        // API-04.2, security review ST-051 S-5: cross-tenant ids answer 404, never 403.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        var create = await host.PostAsync(Branches, stranger, ServiceArea(businessId, Home()));
        var patch = await PatchAsync(host, stranger, branch, new { name = "Taken over" });
        var missing = await host.SendAsync(HttpMethod.Get, $"{Branches}/{Guid.NewGuid()}", owner);
        var missingPatch = await host.SendAsync(HttpMethod.Patch, $"{Branches}/{Guid.NewGuid()}", owner,
            new { name = "Nobody" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" });
        var missingBusiness = await host.PostAsync(Branches, owner, ServiceArea(Guid.NewGuid().ToString(), Home()));

        await AssertProblemAsync(create, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(patch, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(missingPatch, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(missingBusiness, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_branch_manager_edits_their_own_branch_only()
    {
        // 03 §4.5: BRANCH_MANAGER holds branch.* on its branch, and can't add branches.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var manager = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var managed = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        var sibling = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", businessId, managed.GetProperty("id").GetGuid());

        var own = await PatchAsync(host, manager.Token, managed, new { name = "Ravi Plumbing HSR" });
        var siblingRead = await host.SendAsync(HttpMethod.Get, $"{Branches}/{sibling.GetProperty("id")}",
            manager.Token);
        var siblingPatch = await PatchAsync(host, manager.Token, sibling, new { name = "Taken over" });
        var create = await host.PostAsync(Branches, manager.Token, ServiceArea(businessId, Home()));

        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, siblingRead.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, siblingPatch.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
    }

    [Fact]
    public async Task A_drafts_creator_loses_its_branches_once_someone_owns_the_business()
    {
        // API-40.6: an approved claim makes an OWNER, and the creator's draft access ends.
        await using var host = Host();
        var creator = await host.SignInAsync();
        var claimant = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var branch = await CreatedAsync(await host.PostAsync(Branches, creator, ServiceArea(businessId, Home())));
        var path = $"{Branches}/{branch.GetProperty("id").GetString()}";
        await GrantAsync(claimant.UserId, "OWNER", businessId, null);

        var creatorRead = await host.SendAsync(HttpMethod.Get, path, creator);
        var creatorAdd = await host.PostAsync(Branches, creator, ServiceArea(businessId, Home()));
        var ownerRead = await host.SendAsync(HttpMethod.Get, path, claimant.Token);
        var ownerAdd = await host.PostAsync(Branches, claimant.Token, ServiceArea(businessId, Home()));

        Assert.Equal(HttpStatusCode.NotFound, creatorRead.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, creatorAdd.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);
        Assert.Equal(HttpStatusCode.Created, ownerAdd.StatusCode);
    }

    [Fact]
    public async Task An_archived_branch_or_business_is_not_found()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        var other = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE provider.branches SET archived_at = now() WHERE id = @id",
                new { id = branch.GetProperty("id").GetGuid() });

        var archivedBranch = await host.SendAsync(HttpMethod.Get, $"{Branches}/{branch.GetProperty("id")}", owner);
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id::uuid",
                new { id = businessId });
        var ofArchivedBusiness = await host.SendAsync(HttpMethod.Get, $"{Branches}/{other.GetProperty("id")}",
            owner);
        var patchOfArchivedBusiness = await PatchAsync(host, owner, other, new { name = "Ravi Plumbers" });

        Assert.Equal(HttpStatusCode.NotFound, archivedBranch.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ofArchivedBusiness.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, patchOfArchivedBusiness.StatusCode);
    }

    /// <summary>A claim decision's OWNER grant, inside the test's own transaction.</summary>
    private static Task GrantInAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        string businessId) =>
        connection.ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_reason)
            VALUES (@id, @userId, 'OWNER', @businessId::uuid, 'integration test')
            """, new { id = Guid.CreateVersion7(), userId, businessId }, transaction);
}
