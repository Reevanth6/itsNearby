using System.Net;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 2 (design §4, §10; security review R-1): the event each of the four changes really writes takes the
/// branch's and its offers' documents out of search, and brings them back.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EnforcementSearchTests(PostgresFixture database) : OfferIndexingTestBase(database)
{
    [Theory]
    [InlineData("businesses", ProviderEvents.BusinessOperationalStatusChanged)]
    [InlineData("branches", ProviderEvents.BranchUpdated)]
    public async Task A_suspension_leaves_search_and_a_reinstatement_comes_back(string kind, string eventType)
    {
        await using var host = Host();
        var steps = new EnforcementSteps(host, Database);
        var admin = await steps.AdminAsync();
        var (branch, offerId) = await IndexedFanAsync(host);
        await DeliverAsync(ProviderEvents.BranchUpdated, branch.BranchId,
            BranchUpdated(branch, BranchChangedFields.Name));
        Assert.True(await IsFoundAsync(branch.BranchId, offerId));
        var id = kind == "businesses" ? branch.BusinessId : branch.BranchId;

        var suspended = await steps.ChangeAsync(admin, kind, id, "suspend", "FRAUD");
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        await DeliverLatestAsync(eventType, id);
        Assert.Equal((false, false), (await HasDocumentAsync(branch.BranchId), await HasDocumentAsync(offerId)));

        var version = (await ProviderApiTestHost.JsonAsync(suspended)).GetProperty("version").GetInt32();
        Assert.Equal(HttpStatusCode.OK,
            (await steps.ChangeAsync(admin, kind, id, "reinstate", "RESOLVED", version)).StatusCode);
        await DeliverLatestAsync(eventType, id);
        Assert.True(await IsFoundAsync(branch.BranchId, offerId));
    }

    private async Task DeliverLatestAsync(string eventType, Guid aggregateId)
    {
        var payload = await ScalarAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = @eventType AND aggregate_id = @aggregateId ORDER BY id DESC LIMIT 1
            """, new { eventType, aggregateId });
        await DeliverAsync(eventType, aggregateId, payloadJson: payload);
        await RunReindexJobsAsync();
    }

    private async Task<bool> IsFoundAsync(Guid branchId, Guid offerId) =>
        await HasDocumentAsync(branchId) && await HasDocumentAsync(offerId);

    // A document kept but not searchable is as gone as one deleted.
    private async Task<bool> HasDocumentAsync(Guid id) => await TryReadDocumentAsync(id) is { IsSearchable: true };
}
