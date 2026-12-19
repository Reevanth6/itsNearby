using System.Net;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 5: the races a copy's locks close (design §14, §23.12 items 3 and 10; CS-48). Each test holds a row as
/// the other path would, sees the copy wait on it (lesson "a race test proves both sides waited"), then lets it go.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferCopyRaceTests(PostgresFixture database) : OfferCopyTestBase(database)
{
    [Fact]
    public async Task Two_copies_of_one_item_into_one_branch_make_one_offer()
    {
        // The target branch's lock decides, not the unique index: the copy that waited reads the winner's row, 409.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = IdOf(await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId)));
        await using var holder = await HoldBranchAsync(sibling);

        var copies = Enumerable.Range(0, 2).Select(_ => CopyOffersAsync(host, branch.Creator.Token,
            CopyBody(branch.BranchId, sibling, fan))).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessId, 2));
        await holder.ReleaseAsync();
        var answers = await Task.WhenAll(copies);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict],
            answers.Select(answer => answer.StatusCode).Order());
        Assert.Equal(1, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_copy_and_a_create_of_one_item_in_the_target_make_one_offer()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var create = new Dictionary<string, object?>
        {
            ["branchId"] = sibling, ["catalogItemId"] = fan.GetProperty("catalogItemId").GetGuid(),
            ["priceType"] = "FIXED", ["priceAmount"] = 1999
        };
        await using var holder = await HoldBranchAsync(sibling);

        var writes = new[]
        {
            CopyOffersAsync(host, branch.Creator.Token, CopyBody(branch.BranchId, sibling, IdOf(fan))),
            CreateAsync(host, branch.Creator.Token, create)
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessId, 2));
        await holder.ReleaseAsync();
        var answers = await Task.WhenAll(writes);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict],
            answers.Select(answer => answer.StatusCode).Order());
        Assert.Equal(1, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task Copies_each_way_between_two_branches_at_once_both_finish()
    {
        // §23.12 item 3: both lock the branches in id order, so A→B and B→A queue on the same first row instead of
        // each holding one and waiting for the other (40P01).
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var here = IdOf(await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId)));
        var there = IdOf(await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(sibling, "Usha fan",
            brand: "Usha")));
        await using var holder = await HoldBranchAsync(new[] { branch.BranchId, sibling }.Min());

        var copies = new[]
        {
            CopyOffersAsync(host, branch.Creator.Token, CopyBody(branch.BranchId, sibling, here)),
            CopyOffersAsync(host, branch.Creator.Token, CopyBody(sibling, branch.BranchId, there))
        };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessId, 2));
        await holder.ReleaseAsync();
        var answers = await Task.WhenAll(copies);

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.Created, answer.StatusCode));
        Assert.Equal((2, 2), (await OfferCountAsync(branch.BranchId), await OfferCountAsync(sibling)));
    }

    [Fact]
    public async Task A_verification_decision_queued_on_the_business_does_not_stop_the_copys_second_lock()
    {
        // §23.12 item 3: the copy holds the business FOR SHARE from its first branch lock; a decision then waits for
        // FOR UPDATE; the copy's second branch lock asks for the business again, which Postgres grants at once to the
        // transaction that holds it. The copy finishes; the decision runs after it.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var fan = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)));
        await using var holder = await HoldBranchAsync(new[] { branch.BranchId, sibling }.Max());

        var copy = CopyOffersAsync(host, branch.Owner.Token, CopyBody(branch.BranchId, sibling, fan));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessId, 1));
        await using var decider = await Database.DataSource.OpenConnectionAsync();
        await using var deciding = await decider.BeginTransactionAsync();
        var decision = decider.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = branch.BusinessId }, deciding);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessId, 2));
        await holder.ReleaseAsync();

        Assert.Equal(HttpStatusCode.Created, (await copy).StatusCode);
        await decision;
        await deciding.CommitAsync();
        Assert.Equal(1, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_target_branch_archived_while_a_copy_waits_ends_that_copy()
    {
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        var fan = IdOf(await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId)));
        await using var archiver = await Database.DataSource.OpenConnectionAsync();
        await using var archiving = await archiver.BeginTransactionAsync();
        await archiver.ExecuteAsync("""
            UPDATE provider.branches SET archived_at = now(), status = 'ARCHIVED' WHERE id = @id
            """, new { id = sibling }, archiving);

        var copy = CopyOffersAsync(host, branch.Creator.Token, CopyBody(branch.BranchId, sibling, fan));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, archiver.ProcessID));
        await archiving.CommitAsync();

        await AssertProblemAsync(await copy, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(0, await OfferCountAsync(sibling));
    }

    [Fact]
    public async Task A_source_branch_moved_to_another_business_before_the_copy_locks_it_is_not_copied_from()
    {
        // §23.12 item 3: each locked branch must be of the business the first check found. branches.business_id is
        // never updated today, so this is the guard for a later path that would: the move commits after the first
        // check (it held the business, so the copy's first lock waited), and the caller owns both businesses. The
        // source branch is locked second, and its offers still name the first business, so only this check stops it.
        await using var host = Host();
        var (here, hereSibling) = await ManagedPairAsync(host);
        var (there, _) = await ManagedPairAsync(host);
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", here.BusinessIdText, null);
        await GrantAsync(owner.UserId, "OWNER", there.BusinessIdText, null);
        var (from, to) = (new[] { here.BranchId, hereSibling }.Max(), new[] { here.BranchId, hereSibling }.Min());
        var fan = IdOf(await CreatedOfferAsync(host, owner.Token, await FanAsync(from)));
        await using var mover = await Database.DataSource.OpenConnectionAsync();
        await using var moving = await mover.BeginTransactionAsync();
        await mover.ExecuteAsync("""
            SELECT 1 FROM provider.businesses WHERE id = @here FOR UPDATE;
            UPDATE provider.branches SET business_id = @there WHERE id = @from;
            """, new { here = here.BusinessId, there = there.BusinessId, from }, moving);

        var copy = CopyOffersAsync(host, owner.Token, CopyBody(from, to, fan));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, mover.ProcessID));
        await moving.CommitAsync();

        await AssertProblemAsync(await copy, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(0, await OfferCountAsync(to));
    }

    /// <summary>A branch row held <c>FOR NO KEY UPDATE</c>, as another offer write of that branch holds it.</summary>
    private async Task<RowHolder> HoldBranchAsync(Guid branchId)
    {
        var connection = await Database.DataSource.OpenConnectionAsync();
        var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @branchId FOR NO KEY UPDATE",
            new { branchId }, transaction);
        return new RowHolder(connection, transaction);
    }

    /// <summary>A held row lock: released by commit, or by rollback on dispose if a test ends first.</summary>
    private sealed class RowHolder(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public int ProcessId => connection.ProcessID;

        public Task ReleaseAsync() => transaction.CommitAsync();

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
