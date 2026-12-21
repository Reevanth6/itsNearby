using System.Net;
using System.Reflection;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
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
            new TestHostOverrides(Geocoder: Geocoder, Services: services => Decorate(services, NamesFailure.HangsUp)));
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

    [Fact]
    public async Task A_create_is_answered_and_stored_without_names_when_they_cannot_be_read_in_time()
    {
        // Architect review of c1: a stuck taxonomy reload after the commit must not hold the key IN_PROGRESS.
        await using var host = new ProviderApiTestHost(Database, null,
            new TestHostOverrides(Geocoder: Geocoder, Services: services => Decorate(services, NamesFailure.Stuck)));
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var key = NewKey();
        var body = ServiceArea(businessId, Home());

        var first = await CreatedAsync(await host.SendAsync(HttpMethod.Post, Branches, owner, body, key));
        var replay = await host.SendAsync(HttpMethod.Post, Branches, owner, body, key);

        Assert.Equal(JsonValueKind.Null, first.GetProperty("locality").ValueKind);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.True(replay.Headers.Contains("Idempotent-Replayed"));
    }

    [Theory]
    [InlineData(NamesFailure.Throws)]
    [InlineData(NamesFailure.CancelsInside)]
    public async Task A_create_whose_names_fail_after_the_commit_is_answered_unnamed_and_replayed(
        NamesFailure failure)
    {
        // Architect review of main's c1 code (S-62): a taxonomy reload that throws, or a cancel that is not the
        // bound's, must not free the key, or the retry would make a second branch and a second sealed address.
        await using var host = new ProviderApiTestHost(Database, null,
            new TestHostOverrides(Geocoder: Geocoder, Services: services => Decorate(services, failure)));
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var key = NewKey();
        var body = ServiceArea(businessId, Home());

        var first = await CreatedAsync(await host.SendAsync(HttpMethod.Post, Branches, owner, body, key));
        var retry = await host.SendAsync(HttpMethod.Post, Branches, owner, body, key);

        Assert.Equal(JsonValueKind.Null, first.GetProperty("locality").ValueKind);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
        Assert.True(retry.Headers.Contains("Idempotent-Replayed"));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM provider.branches WHERE business_id = @id",
            new { id = Guid.Parse(businessId) }));
    }

    [Fact]
    public async Task Every_idem_endpoint_whose_answer_can_hold_a_private_address_stores_a_shape_for_replays()
    {
        // Architect review of c1 (DB-00.9, S-53): the next such endpoint can't leak by leaving the shape out.
        await using var host = new ProviderApiTestHost(Database);
        var endpoints = host.Auth.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        var idem = endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<IdempotencyKeyRequired>() is not null)
            .ToList();

        // An endpoint that declares no success answer can't be checked by what it answers, so it fails here: each
        // Idem endpoint declares its 2xx answer, a body's type or `.Produces(204)` (architect review of 7d02aa5a).
        var undeclared = idem
            .Where(endpoint => !endpoint.Metadata.OfType<IProducesResponseTypeMetadata>()
                .Any(produced => produced.StatusCode / 100 == 2))
            .Select(endpoint => endpoint.DisplayName);
        var unshaped = idem
            .Where(endpoint => endpoint.Metadata.OfType<IProducesResponseTypeMetadata>()
                .Any(produced => produced.Type is { } type && CanHoldPrivateAddress(type, depth: 2)))
            .Where(endpoint => endpoint.Metadata.GetMetadata<IdempotencyReplayShape>() is null)
            .Select(endpoint => endpoint.DisplayName);
        var shaped = endpoints.Where(endpoint => endpoint.Metadata.GetMetadata<IdempotencyReplayShape>() is not null)
            .Select(endpoint => ((RouteEndpoint)endpoint).RoutePattern.RawText).Order(StringComparer.Ordinal);

        Assert.NotEmpty(idem);
        Assert.Empty(undeclared);
        Assert.Empty(unshaped);
        Assert.Equal(["/v1/provider/branches/", "/v1/provider/branches/{branchId:guid}/publish"], shaped);
    }

    private static bool CanHoldPrivateAddress(Type type, int depth) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(property =>
            property.Name == "PrivateAddress"
            || (depth > 0 && property.PropertyType.Namespace?.StartsWith("ItsNearby", StringComparison.Ordinal) == true
                && CanHoldPrivateAddress(property.PropertyType, depth - 1)));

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

    /// <summary>How the first branch create's names fail after its commit.</summary>
    public enum NamesFailure
    {
        /// <summary>The client hangs up, then the names are read as a cold snapshot reads them.</summary>
        HangsUp,

        /// <summary>The read waits, as a stuck reload would, until the token given ends.</summary>
        Stuck,

        /// <summary>The read throws, as a failing reload would.</summary>
        Throws,

        /// <summary>The read is cancelled by something other than the bound.</summary>
        CancelsInside
    }

    private static void Decorate(IServiceCollection services, NamesFailure failure)
    {
        var registered = services.Single(service => service.ServiceType == typeof(ISearchVocabularySource));
        var implementation = registered.ImplementationType!;
        services.Remove(registered);
        services.AddSingleton(implementation);
        services.AddHttpContextAccessor();
        services.AddSingleton<ISearchVocabularySource>(provider => new FailingNamesVocabulary(
            (ISearchVocabularySource)provider.GetRequiredService(implementation),
            provider.GetRequiredService<IHttpContextAccessor>(), failure));
    }

    /// <summary>
    /// When the first branch create's answer is named, fails by <see cref="NamesFailure"/>. Only a POST to the
    /// branches path counts, so signing in and the draft business are untouched.
    /// </summary>
    private sealed class FailingNamesVocabulary(ISearchVocabularySource inner, IHttpContextAccessor requests,
        NamesFailure failure) : ISearchVocabularySource
    {
        private int hasFailed;

        public async Task<SearchVocabulary> GetAsync(CancellationToken ct)
        {
            if (requests.HttpContext is { Request.Method: "POST", Request.Path.Value: Branches } request
                && Interlocked.Exchange(ref hasFailed, 1) == 0)
            {
                switch (failure)
                {
                    case NamesFailure.Throws:
                        throw new InvalidOperationException("The taxonomy reload failed.");
                    case NamesFailure.CancelsInside:
                        throw new OperationCanceledException("A source's own timeout.");
                    case NamesFailure.Stuck:
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                        break;
                }
                request.Abort();
                ct.ThrowIfCancellationRequested();
            }
            return await inner.GetAsync(ct);
        }
    }
}
