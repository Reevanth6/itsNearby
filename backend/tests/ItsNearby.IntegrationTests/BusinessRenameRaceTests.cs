using System.Net;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0b: the races a rename decision meets (CS-45, CS-48; design §21.6, §22.1). The test holds the
/// business row so the writes queue on it in a known order, sees them wait, then lets them go.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessRenameRaceTests(PostgresFixture database) : BusinessRenameTestBase(database)
{
    [Fact]
    public async Task An_owners_new_rename_that_lands_first_makes_the_decision_stale()
    {
        // The fencing token: the PATCH restarts the request time, so the decision on the old one gets 409.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await BusinessVersionAsync(waiting.BusinessId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBusinessAsync(holder, holding, waiting.BusinessId);

        var patch = PatchAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, version,
            new { displayName = "Meera Designs" });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var decision = DecideAsync(host, moderator.Token, waiting.BusinessId, Approve(waiting.RequestedAt));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await patch).StatusCode);
        await AssertProblemAsync(await decision, HttpStatusCode.Conflict, "conflict");
        var names = await NamesAsync(waiting.BusinessId);
        Assert.Equal((waiting.PublicName, "Meera Designs"), (names.DisplayName, names.PendingDisplayName));
        Assert.Empty(await DecidedEventsAsync(waiting.BusinessId));
    }

    [Fact]
    public async Task A_decision_that_lands_first_makes_the_owners_open_form_stale()
    {
        // Architect §22.1 A3: the decision moves the business version, so the PATCH read before it gets 412.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await BusinessVersionAsync(waiting.BusinessId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBusinessAsync(holder, holding, waiting.BusinessId);

        var decision = DecideAsync(host, moderator.Token, waiting.BusinessId, Reject(waiting.RequestedAt));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var patch = PatchAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, version,
            new { displayName = "Meera Designs" });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        await DecidedAsync(await decision);
        await AssertProblemAsync(await patch, HttpStatusCode.PreconditionFailed, "version_conflict");
        var names = await NamesAsync(waiting.BusinessId);
        Assert.True(names.IsClear);
        Assert.Equal(waiting.PublicName, names.DisplayName);
    }

    [Fact]
    public async Task Two_staff_deciding_at_once_decide_once()
    {
        // The second finds no rename waiting (404) and writes nothing.
        await using var host = Host();
        var waiting = await WaitingRenameAsync(host, isPublished: false);
        var steps = new VerificationSteps(host, Database);
        var first = await steps.StaffAsync();
        var second = await steps.StaffAsync();
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBusinessAsync(holder, holding, waiting.BusinessId);

        var approve = DecideAsync(host, first.Token, waiting.BusinessId, Approve(waiting.RequestedAt));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var reject = DecideAsync(host, second.Token, waiting.BusinessId, Reject(waiting.RequestedAt));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        await DecidedAsync(await approve);
        await AssertProblemAsync(await reject, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(NewName, (await NamesAsync(waiting.BusinessId)).DisplayName);
        Assert.Single(await DecidedEventsAsync(waiting.BusinessId));
        Assert.Empty(await RenameAuditsAsync(waiting.BusinessId, "BUSINESS_RENAME_REJECTED"));
    }

    private static Task LockBusinessAsync(NpgsqlConnection holder, NpgsqlTransaction holding, Guid businessId) =>
        holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @businessId FOR UPDATE", new { businessId },
            holding);
}
