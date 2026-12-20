using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice c1: what a replayed branch write stores and answers (API-03, DB-00.9; security review ST-053 S-53,
/// S-62, S-63). The idempotency table is not the sealed store, so it never holds a private address, and a client
/// that hangs up after the write gets that write's answer when it retries with its key, not a second write.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchReplayTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    private static readonly TimeSpan StoredWithin = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_create_stores_no_private_address_for_replays_and_a_replay_sends_none()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var key = NewKey();
        var body = ServiceArea(businessId, Home(12.9352, 77.6245));

        var first = await CreatedAsync(await host.SendAsync(HttpMethod.Post, Branches, owner, body, key));
        var replay = await CreatedAsync(await host.SendAsync(HttpMethod.Post, Branches, owner, body, key));

        Assert.Equal("4, 2nd Cross", first.GetProperty("privateAddress").GetProperty("line1").GetString());
        Assert.Equal(JsonValueKind.Null, replay.GetProperty("privateAddress").ValueKind);
        Assert.Equal(first.GetProperty("id").GetString(), replay.GetProperty("id").GetString());
        AssertHoldsNoAddress(await StoredAnswerAsync(key));
    }

    [Fact]
    public async Task A_publish_stores_no_private_address_for_replays_and_a_replay_sends_none()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var key = NewKey();
        key["If-Match"] = $"\"{ready.Branch.GetProperty("version").GetInt32()}\"";
        var path = $"{Branches}/{ready.BranchId}/publish";

        var first = await OkAsync(await host.SendAsync(HttpMethod.Post, path, ready.Owner.Token, null, key));
        var replay = await OkAsync(await host.SendAsync(HttpMethod.Post, path, ready.Owner.Token, null, key));

        Assert.Equal("4, 2nd Cross",
            first.GetProperty("branch").GetProperty("privateAddress").GetProperty("line1").GetString());
        Assert.Equal(JsonValueKind.Null, replay.GetProperty("branch").GetProperty("privateAddress").ValueKind);
        AssertHoldsNoAddress(await StoredAnswerAsync(key));
    }

    [Fact]
    public void Only_a_branch_answer_is_reshaped_for_replays()
    {
        Assert.Equal("other", BranchEndpoints.WithoutPrivateAddress("other"));
        Assert.Null(BranchEndpoints.WithoutPrivateAddress(null));
    }

    [Fact]
    public async Task A_create_whose_client_hung_up_is_replayed_to_its_retry_not_made_twice()
    {
        // S-62: the client hangs up just as the answer's locality names are read, after the create committed. A
        // cold taxonomy snapshot waits for its reload with the token it is given, so a cancellable one throws there.
        await using var host = new ProviderApiTestHost(Database, null,
            new TestHostOverrides(Geocoder: Geocoder, Services: HangUpOnTheFirstNamesRead));
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var key = NewKey();
        var body = ServiceArea(businessId, Home());

        await Record.ExceptionAsync(() => host.SendAsync(HttpMethod.Post, Branches, owner, body, key));
        await WaitUntilNotInProgressAsync(key);
        var retry = await host.SendAsync(HttpMethod.Post, Branches, owner, body, key);

        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.True(retry.Headers.Contains("Idempotent-Replayed"));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branches WHERE business_id = @id",
            new { id = Guid.Parse(businessId) }));
    }

    private static Dictionary<string, string> NewKey() => new() { ["Idempotency-Key"] = Guid.NewGuid().ToString() };

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    private static void AssertHoldsNoAddress(string stored)
    {
        Assert.DoesNotContain("2nd Cross", stored);
        Assert.DoesNotContain("Koramangala 4th Block", stored);
        Assert.DoesNotContain("Near the temple", stored);
        Assert.DoesNotContain("560034", stored);
        Assert.DoesNotContain("12.9352", stored);
        Assert.DoesNotContain("77.6245", stored);
    }

    private async Task<string> StoredAnswerAsync(Dictionary<string, string> key)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<string>(
            "SELECT response_body::text FROM platform.idempotency_keys WHERE key = @key",
            new { key = key["Idempotency-Key"] });
    }

    // The server may still be storing the answer when the client has already seen its hang-up.
    private async Task WaitUntilNotInProgressAsync(Dictionary<string, string> key)
    {
        var deadline = DateTimeOffset.UtcNow + StoredWithin;
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        while (await connection.ExecuteScalarAsync<bool>(
                   """
                   SELECT EXISTS (
                       SELECT 1 FROM platform.idempotency_keys WHERE key = @key AND status = 'IN_PROGRESS')
                   """,
                   new { key = key["Idempotency-Key"] }))
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The first create never finished.");
            await Task.Delay(50);
        }
    }

    private static void HangUpOnTheFirstNamesRead(IServiceCollection services)
    {
        var registered = services.Single(service => service.ServiceType == typeof(ISearchVocabularySource));
        var implementation = registered.ImplementationType!;
        services.Remove(registered);
        services.AddSingleton(implementation);
        services.AddHttpContextAccessor();
        services.AddSingleton<ISearchVocabularySource>(provider => new HangingUpVocabulary(
            (ISearchVocabularySource)provider.GetRequiredService(implementation),
            provider.GetRequiredService<IHttpContextAccessor>()));
    }

    /// <summary>
    /// Hangs up the first branch create's request when its answer is named, and then reads as a cold snapshot does.
    /// Only a POST to the branches path counts, so signing in and the draft business are untouched.
    /// </summary>
    private sealed class HangingUpVocabulary(ISearchVocabularySource inner, IHttpContextAccessor requests)
        : ISearchVocabularySource
    {
        private int hasHungUp;

        public Task<SearchVocabulary> GetAsync(CancellationToken ct)
        {
            if (requests.HttpContext is { Request.Method: "POST", Request.Path.Value: Branches } request
                && Interlocked.Exchange(ref hasHungUp, 1) == 0)
            {
                request.Abort();
                ct.ThrowIfCancellationRequested();
            }
            return inner.GetAsync(ct);
        }
    }
}
