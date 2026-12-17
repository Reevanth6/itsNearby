using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4a: the races the publication locks close (CS-45, CS-48; design §16.2). The test holds the business
/// row so the writes wait at the same point, then lets them go together.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchPublicationRaceTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    [Fact]
    public async Task A_verification_revoked_while_a_publish_waits_stops_it()
    {
        // The check reads verification under the business lock, not from the first unlocked read.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("""
            UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id
            """, new { id = ready.BusinessId }, holding);

        var publish = PublishAsync(host, ready.Owner.Token, ready.Branch);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();

        await AssertErrorsAsync(await publish, "business_not_verified");
        Assert.Equal("DRAFT", (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("status")
            .GetString());
    }

    [Theory]
    [InlineData("publish")]
    [InlineData("archive")]
    public async Task An_owner_left_only_managing_the_branch_while_a_change_waits_is_stopped(string action)
    {
        // The owner's permission is checked again under the locks: managing the branch isn't enough (design §16.2).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await GrantAsync(ready.Owner.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = ready.BusinessId }, holding);
        await holder.ExecuteAsync("""
            UPDATE identity.role_assignments SET status = 'REVOKED', revoked_at = now()
            WHERE user_id = @userId AND role = 'OWNER'
            """, new { userId = ready.Owner.UserId }, holding);

        var change = action == "publish"
            ? PublishAsync(host, ready.Owner.Token, ready.Branch)
            : ChangeAsync(host, ready.Owner.Token, ready.Branch, action, "OTHER");
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        await holding.CommitAsync();

        await AssertProblemAsync(await change, HttpStatusCode.NotFound, "not_found");
        Assert.Empty(await AuditsAsync(ready.BranchId));
    }

    [Fact]
    public async Task Two_branches_of_a_draft_business_published_at_once_both_publish_without_a_deadlock()
    {
        // Each publish may publish the business, so each locks it FOR NO KEY UPDATE first: from FOR SHARE, two
        // upgrades would deadlock (40P01).
        await using var host = Host();
        var first = await ReadyBranchAsync(host);
        var second = await CreatedAsync(await host.PostAsync(Branches, first.Owner.Token,
            ServiceArea(first.BusinessId.ToString(), Home())));
        var secondId = second.GetProperty("id").GetGuid();
        await SetAsync(host, first.Owner.Token, second, Areas(Radius(2)));
        await PutOkAsync(host, first.Owner.Token, await ReadAsync(host, first.Owner.Token, secondId), "contacts",
            PhoneContacts("+919876543211"));
        var secondRead = await ReadAsync(host, first.Owner.Token, secondId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = first.BusinessId }, holding);

        var publishes = new[]
        {
            PublishAsync(host, first.Owner.Token, first.Branch), PublishAsync(host, first.Owner.Token, secondRead)
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(publishes);

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.v_public_branches WHERE business_id = @id", first.BusinessId));
    }

    [Fact]
    public async Task A_publish_and_a_patch_at_one_version_change_the_branch_once()
    {
        // CS-48: both lock the branch before comparing its version, so the slower one sees the new version.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = ready.BusinessId }, holding);

        var writes = new[]
        {
            PublishAsync(host, ready.Owner.Token, ready.Branch),
            PatchAsync(host, ready.Owner.Token, ready.Branch, new { name = "Ravi Plumbing Works" })
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(writes);

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.PreconditionFailed);
        Assert.Equal(ready.Branch.GetProperty("version").GetInt32() + 1,
            (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("version").GetInt32());
    }
}
