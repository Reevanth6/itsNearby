using System.Net;
using System.Runtime.CompilerServices;

namespace ItsNearby.ApiTests;

/// <summary>
/// BUG-018: a test's API host leaves memory once the test has disposed it (CS-40, CS-42). Most tests here start a
/// host of their own; ItsNearby.IntegrationTests has the same test for its hosts.
/// </summary>
public sealed class ApiHostReleaseTests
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
    /// A host as most tests use one: started, asked a question, disposed. Its own method, so that no local of the
    /// test still refers to the host when memory is collected.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> StartUseAndDisposeAsync()
    {
        await using var factory = new ApiFactory();
        var response = await factory.CreateClient().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new WeakReference(factory.Services);
    }
}
