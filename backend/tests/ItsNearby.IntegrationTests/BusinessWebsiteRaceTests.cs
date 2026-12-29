using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-121 (design §7; CS-45, CS-48): what a decision on a link meets at the same moment. The test holds the business
/// row so the writes queue on it in a known order, sees them wait, then lets them go.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessWebsiteRaceTests(PostgresFixture database) : BusinessWebsiteTestBase(database)
{
    [Fact]
    public async Task An_owner_s_new_link_that_lands_first_is_never_approved_unread()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await BusinessVersionAsync(waiting.BusinessId);

        var (patch, decision) = await InOrderAsync(waiting.BusinessId,
            () => PatchAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, version,
                new { website = OtherLink }),
            () => DecideAsync(host, moderator.Token, waiting.BusinessId, Approve(Link, waiting.RequestedAt)));

        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        await AssertProblemAsync(decision, HttpStatusCode.Conflict, "conflict");
        var stored = await WebsiteAsync(waiting.BusinessId);
        Assert.Equal((OtherLink, null), (stored.Asked, stored.Approved));
        Assert.Empty(await PayloadsAsync("BusinessWebsiteDecided", waiting.BusinessId));
    }

    [Fact]
    public async Task A_decision_that_lands_first_makes_the_owner_s_open_form_stale()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var version = await BusinessVersionAsync(waiting.BusinessId);

        var (decision, patch) = await InOrderAsync(waiting.BusinessId,
            () => DecideAsync(host, moderator.Token, waiting.BusinessId, Reject(Link, waiting.RequestedAt)),
            () => PatchAsync(host, waiting.Ready.Owner.Token, waiting.BusinessId, version,
                new { description = "Blouses" }));

        await DecidedAsync(decision);
        await AssertProblemAsync(patch, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Null((await WebsiteAsync(waiting.BusinessId)).Asked);
    }

    [Fact]
    public async Task Two_staff_deciding_at_once_decide_once()
    {
        await using var host = Host();
        var waiting = await WaitingWebsiteAsync(host, isPublished: false);
        var steps = new VerificationSteps(host, Database);
        var (first, second) = (await steps.StaffAsync(), await steps.StaffAsync());

        var (approve, reject) = await InOrderAsync(waiting.BusinessId,
            () => DecideAsync(host, first.Token, waiting.BusinessId, Approve(Link, waiting.RequestedAt)),
            () => DecideAsync(host, second.Token, waiting.BusinessId, Reject(Link, waiting.RequestedAt)));

        await DecidedAsync(approve);
        await AssertProblemAsync(reject, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(Link, (await WebsiteAsync(waiting.BusinessId)).Approved);
        Assert.Equal("APPROVE OWN_WEBSITE", await DecidedEventAsync(waiting.BusinessId));
        Assert.Empty(await BusinessAuditsAsync(waiting.BusinessId, "BUSINESS_WEBSITE_REJECTED"));
    }

    [Fact]
    public async Task A_link_the_owner_empties_first_is_not_removed_twice()
    {
        await using var host = Host();
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var ready = await ApprovedWebsiteAsync(host, moderator, isPublished: false);
        var version = await BusinessVersionAsync(ready.BusinessId);

        var (patch, removal) = await InOrderAsync(ready.BusinessId,
            () => PatchAsync(host, ready.Owner.Token, ready.BusinessId, version, new { website = "" }),
            () => RemoveAsync(host, moderator.Token, ready.BusinessId, Removal(Link)));

        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        await AssertProblemAsync(removal, HttpStatusCode.NotFound, "not_found");
        Assert.Empty(await BusinessAuditsAsync(ready.BusinessId, "BUSINESS_WEBSITE_REMOVED"));
    }

    /// <summary>Both writes, the second queued behind the first on the business row.</summary>
    private async Task<(HttpResponseMessage First, HttpResponseMessage Second)> InOrderAsync(Guid businessId,
        Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await LockBusinessAsync(holder, holding, businessId);
        var one = first();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var two = second();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();
        return (await one, await two);
    }
}
