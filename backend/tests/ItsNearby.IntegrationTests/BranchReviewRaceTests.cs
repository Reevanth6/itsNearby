using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 5: the races a staff decision meets (CS-45, CS-48; design §31; architect F8). The test holds a row so
/// the writes queue on it in a known order, sees them wait, then lets them go.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchReviewRaceTests(PostgresFixture database) : BranchReviewTestBase(database)
{
    [Fact]
    public async Task An_owners_patch_that_lands_first_makes_the_decision_stale()
    {
        // The staff member decided on what they saw: a version read before the owner's patch gets 412.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await VersionAsync(shop.BranchId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBranchAsync(holder, holding, shop.BranchId);

        var patch = PatchAsync(host, shop.Owner.Token, shop.Branch, new { name = "Ganesh Stores, 100 Feet Road" });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var decision = DecideAsync(host, moderator.Token, Locations, shop.BranchId, Clear(), version);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await patch).StatusCode);
        await AssertProblemAsync(await decision, HttpStatusCode.PreconditionFailed, "version_conflict");
        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal(("MOVED_FAR", true, version + 1), (flags.LocationReason, flags.HasPendingPoint, flags.Version));
        Assert.Empty(await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided"));
    }

    [Fact]
    public async Task Two_staff_deciding_at_once_decide_once()
    {
        // F8: the second finds the flag gone (404) before it compares versions, and writes nothing.
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var steps = new VerificationSteps(host, Database);
        var first = await steps.StaffAsync();
        var second = await steps.StaffAsync();
        var version = await VersionAsync(shop.BranchId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBranchAsync(holder, holding, shop.BranchId);

        var clear = DecideAsync(host, first.Token, Locations, shop.BranchId, Clear(), version);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var reject = DecideAsync(host, second.Token, Locations, shop.BranchId, Reject(), version);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await clear).StatusCode);
        await AssertProblemAsync(await reject, HttpStatusCode.NotFound, "not_found");
        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal((TwoKilometresNorth.Lat, TwoKilometresNorth.Lon), (flags.PublicLat, flags.PublicLon));
        Assert.Single(await PayloadsAsync(shop.BranchId, "BranchLocationReviewDecided"));
        Assert.Empty(await DecisionAuditsAsync(shop.BranchId, "BRANCH_LOCATION_REJECTED"));
    }

    [Fact]
    public async Task A_decision_waits_for_a_publish_holding_the_business()
    {
        // CS-45: business FOR SHARE first, so a decision can't change a draft's flag in the middle of a publish's
        // checks (the publish holds the business FOR NO KEY UPDATE).
        await using var host = Host();
        var (_, draft) = await FlaggedDraftAsync(host);
        var draftId = draft.GetProperty("id").GetGuid();
        var businessId = draft.GetProperty("businessId").GetGuid();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @businessId FOR NO KEY UPDATE",
            new { businessId }, holding);

        var decision = DecideAsync(host, moderator.Token, Locations, draftId, Clear());
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        Assert.Equal("GPS_FAR_FROM_ADDRESS", (await FlagsAsync(draftId)).LocationReason);
        await holding.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await decision).StatusCode);
        Assert.True((await FlagsAsync(draftId)).IsLocationClear);
    }

    [Fact]
    public async Task An_unpublish_that_lands_first_makes_the_decision_stale_and_leaves_the_point_waiting()
    {
        await using var host = Host();
        var shop = await WaitingShopAsync(host);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await VersionAsync(shop.BranchId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBranchAsync(holder, holding, shop.BranchId);

        var unpublish = ChangeAsync(host, shop.Owner.Token, shop.Branch, "unpublish", "UPDATING_DETAILS");
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var decision = DecideAsync(host, moderator.Token, Locations, shop.BranchId, Clear(), version);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await unpublish).StatusCode);
        await AssertProblemAsync(await decision, HttpStatusCode.PreconditionFailed, "version_conflict");
        var flags = await FlagsAsync(shop.BranchId);
        Assert.Equal(("HIDDEN", "MOVED_FAR", true, Jayanagar, AtTheShop.Lat),
            (flags.Status, flags.LocationReason, flags.HasPendingPoint, flags.PendingLocalityId, flags.PublicLat));
        // The decision at the new version still works.
        Assert.Equal(HttpStatusCode.OK,
            (await DecideAsync(host, moderator.Token, Locations, shop.BranchId, Clear())).StatusCode);
    }

    private static Task LockBranchAsync(Npgsql.NpgsqlConnection holder, Npgsql.NpgsqlTransaction holding,
        Guid branchId) =>
        holder.ExecuteAsync("SELECT 1 FROM provider.branches WHERE id = @branchId FOR UPDATE", new { branchId },
            holding);
}
