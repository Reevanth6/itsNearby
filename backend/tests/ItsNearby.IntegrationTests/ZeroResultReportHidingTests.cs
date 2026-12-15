using System.Data;
using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-026 item 11, security review ST-037 S-1: the zero-result report names a locality only for 10 or more searches
/// over a range of 7 days or more, at the API's own settings; other rows show it hidden, added up per query and
/// filters. Each test uses query words and days of its own.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ZeroResultReportHidingTests(PostgresFixture database)
{
    private const string AdminReport = "/v1/admin/search/zero-results";
    private static readonly Guid Koramangala = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    private static readonly Guid Whitefield = Guid.Parse("0193a000-0000-7000-8000-000000000001");

    [Fact]
    public async Task A_locality_shows_only_for_10_searches_over_7_days_and_hidden_rows_of_a_query_are_added_up()
    {
        // DEC-026 item 11, security review ST-037 S-1: a locality with a few searches could point at one household.
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var day = ZeroResultLog.IndianDayOf(host.Clock.UtcNow).AddDays(-60);
        var (often, rare) = (UniqueWord(), UniqueWord());
        await InsertAsync(new CountedSearch(day, often, Koramangala, 6), new CountedSearch(day.AddDays(3), often,
                Koramangala, 4),
            new CountedSearch(day, rare, Koramangala, 3), new CountedSearch(day, rare, Whitefield, 2),
            new CountedSearch(day, rare, null, 1));
        var week = $"from={day:yyyy-MM-dd}&to={day.AddDays(6):yyyy-MM-dd}";
        var twoDayRange = $"from={day:yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}";

        var weekly = await ReportAsync(host, token, $"{AdminReport}?{week}");
        var twoDays = await ReportAsync(host, token, $"{AdminReport}?{twoDayRange}");

        Assert.Equal([(often, Koramangala, "Koramangala", false, 10L), (rare, null, null, true, 5L),
            (rare, null, null, false, 1L)], HiddenOf(weekly, often, rare));
        Assert.Equal([(often, null, null, true, 6L), (rare, null, null, true, 5L), (rare, null, null, false, 1L)],
            HiddenOf(twoDays, often, rare));
    }

    [Fact]
    public async Task A_report_for_one_locality_over_fewer_than_7_days_is_refused()
    {
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var today = ZeroResultLog.IndianDayOf(host.Clock.UtcNow);

        var refused = await host.SendSignedInAsync(HttpMethod.Get,
            $"{AdminReport}?from={today.AddDays(-5):yyyy-MM-dd}&to={today:yyyy-MM-dd}&localityId={Koramangala}", token);
        var allowed = await host.SendSignedInAsync(HttpMethod.Get,
            $"{AdminReport}?from={today.AddDays(-6):yyyy-MM-dd}&to={today:yyyy-MM-dd}&localityId={Koramangala}", token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    private AuthTestHost Host() => new(database);

    private async Task<string> ModeratorTokenAsync(AuthTestHost host)
    {
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'MODERATOR')
            """, new { id = Guid.CreateVersion7(), userId = StaffFactorSteps.UserIdOf(signedIn) });
        await StaffFactorSteps.VerifiedAsync(
            database.DataSource, StaffFactorSteps.UserIdOf(signedIn), host.Clock.UtcNow);
        return AuthTestHost.AccessTokenOf(signedIn);
    }

    private static async Task<JsonElement> ReportAsync(AuthTestHost host, string token, string url)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    /// <summary>The items for <paramref name="words"/>: query, locality, its name, whether hidden, and count.</summary>
    private static List<(string? Query, Guid? LocalityId, string? LocalityName, bool Hidden, long SearchCount)>
        HiddenOf(JsonElement report, params string[] words) =>
        report.GetProperty("items").EnumerateArray()
            .Where(item => words.Contains(item.GetProperty("normalizedQuery").GetString()))
            .Select(item => (
                item.GetProperty("normalizedQuery").GetString(),
                item.GetProperty("localityId").ValueKind == JsonValueKind.Null
                    ? (Guid?)null
                    : item.GetProperty("localityId").GetGuid(),
                item.GetProperty("localityName").GetString(),
                item.GetProperty("localityHidden").GetBoolean(),
                item.GetProperty("searchCount").GetInt64())).ToList();

    private async Task InsertAsync(params CountedSearch[] counts)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        foreach (var counted in counts)
        {
            var parameters = new DynamicParameters(new
            {
                id = Guid.CreateVersion7(),
                counted.NormalizedQuery,
                counted.LocalityId,
                counted.SearchCount
            });
            parameters.Add("day", counted.Day, DbType.Date);
            await connection.ExecuteAsync("""
                INSERT INTO search.zero_result_searches
                  (id, day, normalized_query, locality_id, filters, search_count, last_searched_at)
                VALUES (@id, @day, @NormalizedQuery, @LocalityId, '{}', @SearchCount, now())
                """, parameters);
        }
    }

    /// <summary>A word of 12 letters no seed or other test uses.</summary>
    private static string UniqueWord() =>
        "zq" + string.Concat(Guid.NewGuid().ToString("N")[..10].Select(digit => (char)('a' + Convert.ToInt32(
            digit.ToString(), 16))));

    private sealed record CountedSearch(DateOnly Day, string NormalizedQuery, Guid? LocalityId, int SearchCount);
}
