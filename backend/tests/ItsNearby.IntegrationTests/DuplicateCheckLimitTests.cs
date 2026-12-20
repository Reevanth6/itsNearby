using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-40.2's per-user limit (security ST-050 S-3) and the creates that share it (API-40.3, security ST-053 S-30 and
/// S-40): 30 checks an hour, 100 a day; the seeded "Sharma Plumbing" (ST-040) is the name a create is warned about.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DuplicateCheckLimitTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task The_duplicate_check_is_limited_per_user()
    {
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();
        var statuses = new List<HttpStatusCode>();

        for (var check = 0; check <= 30; check++)
            statuses.Add((await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check", caller,
                new { name = "Meera Tailoring Works" })).StatusCode);
        var otherUser = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check",
            await host.SignInAsync(), new { name = "Meera Tailoring Works" });

        Assert.All(statuses.Take(30), status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[30]);
        Assert.Equal(HttpStatusCode.OK, otherUser.StatusCode);
    }

    [Fact]
    public async Task A_create_that_names_candidates_counts_against_the_duplicate_check_limit()
    {
        // Security ST-053 S-30: a create's 409 lists candidates as the check does, so it shares the check's limit.
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();
        var warnings = new List<HttpStatusCode>();
        // Under the limit, a create that finds no candidate takes none of it: the 30 warnings below still fit.
        var unlikeFirst = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Meera Tailoring Works", primaryCategoryId = Plumbing });

        for (var create = 0; create < 30; create++)
            warnings.Add((await host.PostAsync("/v1/provider/businesses", caller,
                new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing })).StatusCode);
        var limited = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing });
        var check = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check", caller,
            new { name = "Meera Tailoring Works" });
        var unlike = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Lakshmi Flower Stall", primaryCategoryId = Plumbing });
        var acknowledged = await host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing, acknowledgeDuplicates = true });

        Assert.Equal(HttpStatusCode.Created, unlikeFirst.StatusCode);
        Assert.All(warnings, status => Assert.Equal(HttpStatusCode.Conflict, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", (await ProviderApiTestHost.JsonAsync(limited)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.TooManyRequests, check.StatusCode);
        // S-40: over the limit, a create that could list candidates is refused before it looks, so a 429 and a 201
        // no longer tell a match from a miss; one that acknowledges them lists none and goes ahead.
        Assert.Equal(HttpStatusCode.TooManyRequests, unlike.StatusCode);
        Assert.Equal(HttpStatusCode.Created, acknowledged.StatusCode);
    }

    [Fact]
    public async Task A_check_taking_the_last_permit_during_a_create_s_lookup_leaves_the_create_none()
    {
        // S-30/S-40: the create passed the probe with one permit left; while its lookup is held, a check takes that
        // permit, so the create's candidates find no lease and it answers 429, never a 409 past the limit.
        await using var host = new ProviderApiTestHost(database);
        var caller = await host.SignInAsync();
        for (var check = 0; check < 29; check++)
            Assert.Equal(HttpStatusCode.OK, (await host.SendAsync(HttpMethod.Post,
                "/v1/provider/businesses/duplicate-check", caller, new { name = "Meera Tailoring Works" })).StatusCode);
        await using var holder = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        // The lookup reads branch contacts (DuplicateFinder); the probe and the check's lease come before it.
        await holder.ExecuteAsync("LOCK TABLE provider.branch_contacts IN ACCESS EXCLUSIVE MODE",
            transaction: transaction);

        var create = host.PostAsync("/v1/provider/businesses", caller,
            new { displayName = "Sharma Plumbing", primaryCategoryId = Plumbing });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 1));
        var lastCheck = host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check", caller,
            new { name = "Meera Tailoring Works" });
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, 2));
        await transaction.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await lastCheck).StatusCode);
        var refused = await create;
        Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"),
            (refused.StatusCode, (await ProviderApiTestHost.JsonAsync(refused)).GetProperty("code").GetString()));
    }
}
