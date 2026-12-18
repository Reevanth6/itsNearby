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
        for (var index = 0; index < HostCount; index++)
            hosts.Add(await StartUseAndDisposeAsync());

        await HostMemory.CollectAsync(hosts);

        Assert.Equal(0, hosts.Count(host => host.IsAlive));
    }

    /// <summary>
    /// A host as most tests use one: started, asked a rate-limited question, disposed. Its own method, so that no
    /// local of the test still refers to the host when memory is collected.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> StartUseAndDisposeAsync()
    {
        await using var host = new AuthTestHost(database);
        var response = await host.Client.GetAsync("/v1/categories");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new WeakReference(host.Services);
    }
}
