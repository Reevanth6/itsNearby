using System.Data;
using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-037 (DEC-027 item 2): an answered, typed first page understood as a catalog category adds one to
/// <c>search.searched_names</c> for that category, its Indian day and its locality, once a day per address; the worker
/// purges the counts after 90 days. Other tests in the collection search too, so each test reads how much its own
/// searches added, or uses days of its own.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchedNameSearchTests(PostgresFixture database)
{
    private const string PlumberNearKoramangala = "/v1/search?q=plumber&lat=12.9352&lon=77.6245";
    private static readonly Guid Koramangala = Guid.Parse("0193a000-0000-7000-8000-000000000002");

    [Fact]
    public async Task A_search_understood_as_a_category_is_counted_once_a_day_per_address_and_nothing_personal()
    {
        await using var home = Host(IPAddress.Parse("49.207.1.10"));
        var plumbing = await CategoryOfAsync(home, PlumberNearKoramangala);
        var day = ZeroResultLog.IndianDayOf(home.Clock.UtcNow);
        var before = await CountOfAsync(day, plumbing);

        await SearchAsync(home, PlumberNearKoramangala);
        await SearchAsync(home, PlumberNearKoramangala);

        // CategoryOfAsync's search counted this address already; the two after it add nothing.
        Assert.Equal(before, await CountOfAsync(day, plumbing));
        var columns = await QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'search' AND table_name = 'searched_names'
            """);
        string[] personalWords = ["user", "session", "device", "lat", "lon", "address", "ip", "query", "raw"];
        Assert.DoesNotContain(columns,
            column => personalWords.Any(word => column.Split('_').Contains(word, StringComparer.Ordinal)));
    }

    [Fact]
    public async Task Searches_counting_the_same_row_at_once_are_all_counted()
    {
        // CS-46, CS-48: replicas meet on the row's unique key; the upsert keeps every count. The in-memory test
        // server has no client address, so every search counts.
        await using var host = Host(null);
        var plumbing = await CategoryOfAsync(host, PlumberNearKoramangala);
        var day = ZeroResultLog.IndianDayOf(host.Clock.UtcNow);
        var before = await CountOfAsync(day, plumbing);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SearchAsync(host, PlumberNearKoramangala)));

        Assert.Equal(before + 8, await CountOfAsync(day, plumbing));
    }

    [Fact]
    public async Task The_worker_purges_counts_older_than_90_indian_days()
    {
        var clock = new TestClock();
        var today = ZeroResultLog.IndianDayOf(clock.UtcNow);
        var (kept, purged) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await InsertAsync(today.AddDays(-89), kept);
        await InsertAsync(today.AddDays(-90), purged);

        var cleanup = new SearchRetentionCleanup(clock, new SearchRetentionOptions());
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await cleanup.HandleAsync(new JobExecution(Guid.CreateVersion7(), cleanup.JobType, "{}", 1, null,
                connection, transaction), CancellationToken.None);
            await transaction.CommitAsync();
        }

        Assert.Equal([kept], await QueryAsync<Guid>("""
            SELECT locality_id FROM search.searched_names WHERE locality_id = ANY(@ids)
            """, new { ids = new[] { kept, purged } }));
    }

    /// <summary>With time for every search and its count, and guests who may search in bursts.</summary>
    private AuthTestHost Host(IPAddress? clientAddress) =>
        new(database, new TestHostOverrides(ClientIpAddress: clientAddress),
            UnhurriedSearch.Settings([("RateLimiting:Guest:BurstRequests", "500")]));

    /// <summary>Searches, and returns the category the API understood (failing if it understood none).</summary>
    private static async Task<Guid> CategoryOfAsync(AuthTestHost host, string url)
    {
        var category = (await SearchAsync(host, url)).GetProperty("query").GetProperty("interpretedCategory");
        Assert.Equal(JsonValueKind.Object, category.ValueKind);
        return category.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> SearchAsync(AuthTestHost host, string url)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, url, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    private async Task<long> CountOfAsync(DateOnly day, Guid categoryId)
    {
        var parameters = new DynamicParameters(new { categoryId, Koramangala });
        parameters.Add("day", day, DbType.Date);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<long>("""
            SELECT coalesce(sum(search_count), 0) FROM search.searched_names
            WHERE day = @day AND name_kind = 'CATEGORY' AND category_id = @categoryId AND locality_id = @Koramangala
            """, parameters);
    }

    private async Task InsertAsync(DateOnly day, Guid localityId)
    {
        var parameters = new DynamicParameters(new { id = Guid.CreateVersion7(), localityId });
        parameters.Add("day", day, DbType.Date);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO search.searched_names (id, day, locality_id, name_kind, brand_name, search_count)
            VALUES (@id, @day, @localityId, 'BRAND', 'Bosch', 1)
            """, parameters);
    }

    private async Task<List<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }
}
