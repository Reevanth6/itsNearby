using System.Diagnostics;
using System.Net;
using Dapper;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-025 item 2: a search the database can't answer in time is refused, with when to try again, and the next one is
/// answered. The API has one connection here, so a search that kept it would leave none for the next.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchOverloadTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly (string Key, string Value) OneConnection = ("Database:MaxPoolSize", "1");

    /// <summary>Long enough for the search that is answered, on a slow CI machine too.</summary>
    private static readonly (string Key, string Value)[] ReadsOfTwoSeconds =
        [("Search:ProbeTimeoutMs", "1000"), ("Search:ReadTimeoutMs", "2000")];

    [Fact]
    public async Task A_search_that_gets_no_connection_in_time_is_refused()
    {
        await SeedAsync([OfferAt(1)]);
        await using var api = Api(OneConnection, ("Search:ConnectionWaitMs", "200"),
            ("Search:BusyRetryAfterSeconds", "7"));
        var client = await ReadyClientAsync(api);

        HttpResponseMessage refused;
        await using (await api.Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync())
            refused = await client.GetAsync(Near("ceiling fan"));

        await AssertTooBusyAsync(refused, retryAfterSeconds: 7);
        Assert.Single(ResultsOf(await SearchAsync(client, Near("ceiling fan"))));
    }

    [Fact]
    public async Task A_search_whose_reads_take_too_long_is_refused()
    {
        // Every read of the documents waits for the lock, as it would for a database with no time.
        await SeedAsync([OfferAt(1)]);
        await using var api = Api([OneConnection, .. ReadsOfTwoSeconds]);
        var client = await ReadyClientAsync(api);

        HttpResponseMessage refused;
        await using (var blocker = await Database.DataSource.OpenConnectionAsync())
        await using (var transaction = await blocker.BeginTransactionAsync())
        {
            await blocker.ExecuteAsync("LOCK TABLE search.search_documents IN ACCESS EXCLUSIVE MODE",
                transaction: transaction);
            refused = await client.GetAsync(Near("ceiling fan"));
        }

        await AssertTooBusyAsync(refused, retryAfterSeconds: 5);
        Assert.Single(ResultsOf(await SearchAsync(client, Near("ceiling fan"))));
    }

    [Fact]
    public async Task A_connection_that_stops_answering_costs_one_search()
    {
        // Npgsql ignores a cancel until a reused connection has answered its reset, which a stopped backend never does.
        // So the search ends at the command timeout, not at ReadTimeoutMs. Npgsql then waits its Cancellation Timeout,
        // gives the connection up, and the pool opens another.
        const string applicationName = "stops-answering";
        await SeedAsync([OfferAt(1)]);
        await using var api = Api([OneConnection, .. ReadsOfTwoSeconds, ("Database:CommandTimeoutSeconds", "3"),
            ("ConnectionStrings:Postgres",
                $"{Database.ConnectionString};Application Name={applicationName};Cancellation Timeout=500")]);
        var client = await ReadyClientAsync(api);
        var processId = Assert.Single(await QueryAsync<int>(
            "SELECT pid FROM pg_stat_activity WHERE application_name = @applicationName", new { applicationName }));

        await Database.RunInContainerAsync($"kill -STOP {processId}");
        try
        {
            var waited = Stopwatch.StartNew();
            await AssertTooBusyAsync(await client.GetAsync(Near("ceiling fan")), retryAfterSeconds: 5);
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), $"The refusal took {waited.Elapsed}.");
            Assert.Single(ResultsOf(await SearchAsync(client, Near("ceiling fan"))));
        }
        finally
        {
            await Database.RunInContainerAsync($"kill -CONT {processId}");
        }
    }

    /// <summary>A client of an API that has finished starting, which takes its one connection for a while.</summary>
    private static async Task<HttpClient> ReadyClientAsync(DatabaseApiFactory api)
    {
        var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await ReadinessProbe.ReadyResponseAsync(client)).StatusCode);
        return client;
    }

    private static async Task AssertTooBusyAsync(HttpResponseMessage response, int retryAfterSeconds)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(retryAfterSeconds), response.Headers.RetryAfter?.Delta);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(ErrorCodes.DependencyUnavailable,
            (await ProblemOfAsync(response)).GetProperty("code").GetString());
    }
}
