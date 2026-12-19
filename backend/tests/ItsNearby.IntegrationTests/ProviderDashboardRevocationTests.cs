using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2 (API-04.2, CS-48): each write checks the caller on a short read, then again on the locked rows. A
/// business archived while the write waits for its lock is the 404 the second check gives, and nothing is written.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProviderDashboardRevocationTests(PostgresFixture database)
    : ProviderDashboardWriteTestBase(database)
{
    [Fact]
    public async Task Special_hours_added_while_the_business_is_archived_are_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);

        var response = await ArchivedWhileWaitingAsync(ready.BusinessId,
            () => AddSpecialAsync(host, ready.Owner.Token, ready.BranchId, Closed(today, today)));

        await AssertNotFoundAsync(response, "No such branch.");
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branch_special_hours WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task Special_hours_removed_while_the_business_is_archived_stay()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var today = TodayOf(host);
        var row = await AddSpecialHoursAsync(ready.BranchId, today.AddDays(1), today.AddDays(1), "CLOSED");

        var response = await ArchivedWhileWaitingAsync(ready.BusinessId, () => host.SendAsync(HttpMethod.Delete,
            $"{SpecialHoursPath(ready.BranchId)}/{row}", ready.Owner.Token));

        await AssertNotFoundAsync(response, "No such branch or special hours.");
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branch_special_hours WHERE branch_id = @id", ready.BranchId));
    }

    [Fact]
    public async Task A_live_status_set_while_the_business_is_archived_is_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");

        var response = await ArchivedWhileWaitingAsync(ready.BusinessId, () => SetLiveAsync(host, ready.Owner.Token,
            ready.BranchId, new { status = "BUSY", durationHours = 1 }));

        await AssertNotFoundAsync(response, "No such branch.");
        Assert.Empty(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task A_live_status_cleared_while_the_business_is_archived_stays()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await SetLiveStatusAsync(ready.BranchId, "BUSY", setMinutesAgo: 1, endsInMinutes: 30);

        var response = await ArchivedWhileWaitingAsync(ready.BusinessId,
            () => host.SendAsync(HttpMethod.Delete, LiveStatusPath(ready.BranchId), ready.Owner.Token));

        await AssertNotFoundAsync(response, "No such branch.");
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branch_live_status WHERE branch_id = @id", ready.BranchId));
        Assert.Empty(await PayloadsAsync("LiveStatusChanged", ready.BranchId));
    }

    [Fact]
    public async Task An_operational_status_set_while_the_business_is_archived_is_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);

        var response = await ArchivedWhileWaitingAsync(ready.BusinessId, () => SetOperationalAsync(host,
            ready.Owner.Token, ready.BusinessId, version, new { status = "TEMPORARILY_CLOSED", reasonCode = "OTHER" }));

        await AssertNotFoundAsync(response, "No such business.");
        Assert.Empty(await PayloadsAsync("BusinessOperationalStatusChanged", ready.BusinessId));
    }

    /// <summary>
    /// Holds the business <c>FOR UPDATE</c>, starts the write, waits until it is blocked on that lock, archives the
    /// business and commits; returns the write's answer.
    /// </summary>
    private async Task<HttpResponseMessage> ArchivedWhileWaitingAsync(Guid businessId,
        Func<Task<HttpResponseMessage>> write)
    {
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @businessId FOR UPDATE",
            new { businessId }, transaction);

        var answer = write();
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await holder.ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @businessId",
            new { businessId }, transaction);
        await transaction.CommitAsync();
        var response = await answer;
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        return response;
    }
}
