using System.Net;
using System.Runtime.CompilerServices;
using ItsNearby.ApiTests;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-018: a test's API host leaves memory once the test has disposed it (CS-40, CS-42). Almost every test here
/// starts a host of its own, each with its copy of the search vocabulary, so a run that releases none holds them all
/// until it ends.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ApiHostReleaseTests(PostgresFixture database)
{
    private const int HostCount = 3;

    [Fact]
    public async Task A_disposed_api_host_is_released()
    {
        var hosts = new List<WeakReference>();
        var disposals = new List<RateLimiterDisposal>();
        for (var index = 0; index < HostCount; index++)
        {
            var (host, disposal) = await StartUseAndDisposeAsync();
            hosts.Add(host);
            disposals.Add(disposal);
        }

        await HostMemory.CollectAsync(hosts);

        // The API always limits rates, so a host whose disposal found no limiter left one running (BUG-018): ASP.NET
        // Core keeps them somewhere RateLimiterDisposal doesn't look.
        Assert.All(disposals, disposal => Assert.True(disposal.DisposedLimiterCount > 0,
            "No rate limiter was found in the test host's pipeline, so none was disposed: check where this ASP.NET "
            + "Core version's RateLimitingMiddleware keeps its limiters."));
        Assert.Equal(0, hosts.Count(host => host.IsAlive));
    }

    /// <summary>
    /// A host as most tests use one: started, asked a rate-limited question, disposed. Its own method, so that no
    /// local of the test still refers to the host when memory is collected.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<(WeakReference Host, RateLimiterDisposal Disposal)> StartUseAndDisposeAsync()
    {
        await using var host = new AuthTestHost(database);
        var response = await host.Client.GetAsync("/v1/categories");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (new WeakReference(host.Services), RateLimiterDisposal.Of(host.Services));
    }
}
