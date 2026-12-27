using System.Data;
using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-020 part 4 (ST-033): searches that found nothing are counted anonymously in
/// <c>search.zero_result_searches</c> by Indian day, masked query, locality and the names of the filters that narrowed
/// them (item 7), and moderators and platform admins
/// read the counts through <c>GET /v1/admin/search/zero-results</c>; the worker purges them after 90 days. Other
/// tests in the collection search too, so each test uses query words of its own and, for the report, days of its own.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ZeroResultSearchTests(PostgresFixture database)
{
    private const string AdminReport = "/v1/admin/search/zero-results";
    private const string NearKoramangala = "lat=12.9352&lon=77.6245";
    private static readonly Guid Koramangala = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    private static readonly Guid Whitefield = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    private const string Plumbing = "0193b000-0000-7000-8000-000000000011";

    [Fact]
    public async Task A_search_that_found_nothing_is_counted_by_day_masked_query_and_locality_and_nothing_personal()
    {
        await using var host = Host();
        var word = UniqueWord();
        var signedIn = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        await SearchAsync(host, null, $"/v1/search?q={word}+98450+12345&{NearKoramangala}");
        await SearchAsync(host, signedIn, $"/v1/search?q={word}+9845012345&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&localityId={Whitefield}");
        await SearchAsync(host, null, $"/v1/search?q={word}+in+whitefield&{NearKoramangala}");
        // An email address or a UPI ID names someone: not counted at all (ST-033 security review).
        await SearchAsync(host, null, $"/v1/search?q={word}+rahul.k%40example.com&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}+rahul%40okaxis&{NearKoramangala}");

        var today = ZeroResultLog.IndianDayOf(host.Clock.UtcNow);
        Assert.Equal(
        [
            new CountedSearch(today, $"{word} #", Koramangala, 2),
            new CountedSearch(today, word, Whitefield, 2)
        ], await CountsOfAsync(word));
        var columns = await QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'search' AND table_name = 'zero_result_searches'
            """);
        string[] personalWords = ["user", "session", "device", "lat", "lon", "origin", "raw"];
        Assert.DoesNotContain(columns,
            column => personalWords.Any(word => column.Contains(word, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_narrowed_search_is_counted_apart_with_the_names_of_its_filters_and_no_values()
    {
        // DEC-020 item 7: "verified plumbers" or "something cheaper" nobody offers, for ops to recruit or verify.
        await using var host = Host();
        var word = UniqueWord();
        var everyFilter = $"radiusKm=5&autoExpand=false&categoryId={Plumbing}&resultKinds=PROVIDER&priceType=FIXED"
            + "&minPrice=100&maxPrice=500&minRating=4&inStockOnly=true&verifiedOnly=true";

        await SearchAsync(host, null, $"/v1/search?q={word}&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&sort=DISTANCE&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&verifiedOnly=true&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&maxPrice=500&verifiedOnly=true&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&verifiedOnly=true&maxPrice=900&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&{everyFilter}&{NearKoramangala}");

        var today = ZeroResultLog.IndianDayOf(host.Clock.UtcNow);
        Assert.Equal(
        [
            new CountedSearch(today, word, Koramangala, 2),
            new CountedSearch(today, word, Koramangala, 2, "MAX_PRICE,VERIFIED"),
            new CountedSearch(today, word, Koramangala, 1, "RADIUS,NO_AUTO_EXPAND,CATEGORY,RESULT_KINDS,PRICE_TYPES,"
                + "MIN_PRICE,MAX_PRICE,MIN_RATING,IN_STOCK,VERIFIED"),
            new CountedSearch(today, word, Koramangala, 1, "VERIFIED")
        ], await CountsOfAsync(word));
    }

    [Fact]
    public async Task Every_filter_name_the_log_can_write_is_allowed_by_the_table()
    {
        // A filter named in ZeroResultLog without a migration widening 0024's CHECK would fail each count it narrows.
        var word = UniqueWord();
        var everyName = string.Join(',', ZeroResultLog.FilterNames);
        var today = ZeroResultLog.IndianDayOf(DateTimeOffset.UtcNow);

        await InsertAsync(new CountedSearch(today, word, null, 1, everyName));

        Assert.Equal(everyName, Assert.Single(await CountsOfAsync(word)).Filters);
    }

    [Fact]
    public async Task Searches_counting_the_same_row_at_once_are_all_counted()
    {
        // CS-46, CS-48: replicas meet on the row's unique key; the upsert keeps every count.
        await using var host = Host();
        var word = UniqueWord();

        await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => SearchAsync(host, null, $"/v1/search?q={word}&{NearKoramangala}")));

        Assert.Equal(8, Assert.Single(await CountsOfAsync(word)).SearchCount);
    }

    [Fact]
    public async Task A_search_far_from_every_locality_is_counted_once_per_query_and_day_under_none()
    {
        // NULLS NOT DISTINCT: "no locality" is one row, not one per search.
        await using var host = Host(("Search:ZeroResults:MaxLocalityDistanceKm", "0.001"));
        var word = UniqueWord();

        await SearchAsync(host, null, $"/v1/search?q={word}&{NearKoramangala}");
        await SearchAsync(host, null, $"/v1/search?q={word}&{NearKoramangala}");

        var counted = Assert.Single(await CountsOfAsync(word));
        Assert.Equal((null, 2), (counted.LocalityId, counted.SearchCount));
    }

    [Fact]
    public async Task The_report_lists_the_most_searched_queries_per_locality_over_the_days_asked_with_their_names()
    {
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var day = ZeroResultLog.IndianDayOf(host.Clock.UtcNow).AddDays(-40);
        var (often, sometimes, nowhere, gone, before) =
            (UniqueWord(), UniqueWord(), UniqueWord(), UniqueWord(), UniqueWord());
        var removedLocality = Guid.CreateVersion7();
        await InsertAsync(
            new CountedSearch(day, often, Koramangala, 5), new CountedSearch(day.AddDays(1), often, Koramangala, 4),
            new CountedSearch(day, sometimes, Whitefield, 7), new CountedSearch(day, nowhere, null, 2),
            new CountedSearch(day.AddDays(1), gone, removedLocality, 1),
            new CountedSearch(day.AddDays(-1), before, Koramangala, 100));
        var range = $"from={day:yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}";

        var english = await ReportAsync(host, token, $"{AdminReport}?{range}");
        var kannada = await ReportAsync(host, token, $"{AdminReport}?{range}&lang=kn&localityId={Koramangala}");
        var top = await ReportAsync(host, token, $"{AdminReport}?{range}&limit=1");

        Assert.Equal((day, day.AddDays(1)), (DateOnly.Parse(english.GetProperty("from").GetString()!),
            DateOnly.Parse(english.GetProperty("to").GetString()!)));
        Assert.Equal(
        [
            (often, Koramangala, "Koramangala", 9L), (sometimes, Whitefield, "Whitefield", 7L),
            (nowhere, null, null, 2L), (gone, removedLocality, null, 1L)
        ], ItemsOf(english));
        Assert.Equal([(often, Koramangala, "ಕೋರಮಂಗಲ", 9L)], ItemsOf(kannada));
        Assert.Equal([(often, Koramangala, "Koramangala", 9L)], ItemsOf(top));
        var item = english.GetProperty("items")[0];
        Assert.True(item.TryGetProperty("lastSearchedAt", out _));
    }

    [Fact]
    public async Task The_report_names_each_rows_filters_and_shows_only_filtered_or_unfiltered_searches_when_asked()
    {
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var day = ZeroResultLog.IndianDayOf(host.Clock.UtcNow).AddDays(-45);
        var word = UniqueWord();
        await InsertAsync(new CountedSearch(day, word, Koramangala, 3),
            new CountedSearch(day, word, Koramangala, 5, "VERIFIED"),
            new CountedSearch(day.AddDays(1), word, Koramangala, 2, "VERIFIED"),
            new CountedSearch(day, word, Koramangala, 1, "MAX_PRICE,VERIFIED"));
        var range = $"from={day:yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}&localityId={Koramangala}";

        var both = await ReportAsync(host, token, $"{AdminReport}?{range}");
        var filtered = await ReportAsync(host, token, $"{AdminReport}?{range}&filtered=true");
        var unfiltered = await ReportAsync(host, token, $"{AdminReport}?{range}&filtered=false");

        Assert.Equal([(word, "VERIFIED", 7L), (word, "", 3L), (word, "MAX_PRICE,VERIFIED", 1L)], FiltersOf(both));
        Assert.Equal([(word, "VERIFIED", 7L), (word, "MAX_PRICE,VERIFIED", 1L)], FiltersOf(filtered));
        Assert.Equal([(word, "", 3L)], FiltersOf(unfiltered));
    }

    [Fact]
    public async Task A_kannada_report_names_a_locality_without_a_kannada_name_in_english()
    {
        // The gazetteer drops OSM's Kannada name for "Jayanagar 1st Block" (its block number differs).
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var day = ZeroResultLog.IndianDayOf(host.Clock.UtcNow).AddDays(-50);
        var word = UniqueWord();
        var firstBlock = (await QueryAsync<Guid>("""
            SELECT id FROM taxonomy.localities WHERE name_en = 'Jayanagar 1st Block' AND name_kn IS NULL
            """)).Single();
        await InsertAsync(new CountedSearch(day, word, firstBlock, 3));

        var kannada = await ReportAsync(host, token,
            $"{AdminReport}?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&lang=kn&localityId={firstBlock}");

        Assert.Equal([(word, firstBlock, "Jayanagar 1st Block", 3L)], ItemsOf(kannada));
    }

    [Fact]
    public async Task The_report_covers_the_last_seven_indian_days_unless_asked()
    {
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);
        var today = ZeroResultLog.IndianDayOf(host.Clock.UtcNow);
        var (inside, outside) = (UniqueWord(), UniqueWord());
        // Counts no other test reaches, so both would top the list if they were in range.
        await InsertAsync(new CountedSearch(today.AddDays(-6), inside, null, 1_000_000),
            new CountedSearch(today.AddDays(-7), outside, null, 1_000_001));

        var report = await ReportAsync(host, token, AdminReport);

        Assert.Equal((today.AddDays(-6), today), (DateOnly.Parse(report.GetProperty("from").GetString()!),
            DateOnly.Parse(report.GetProperty("to").GetString()!)));
        Assert.Equal(inside, report.GetProperty("items")[0].GetProperty("normalizedQuery").GetString());
        Assert.DoesNotContain(ItemsOf(report), listed => listed.Query == outside);
    }

    [Theory]
    [InlineData("from=2026-12-08&to=2026-12-07")]
    [InlineData("from=2026-09-08&to=2026-12-07")]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    public async Task A_report_range_over_90_days_backwards_or_a_limit_outside_1_to_200_is_refused(string query)
    {
        await using var host = Host();
        var token = await ModeratorTokenAsync(host);

        var refused = await host.SendSignedInAsync(HttpMethod.Get, $"{AdminReport}?{query}", token);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(refused));
    }

    [Fact]
    public async Task The_report_is_never_stored_by_a_browser_or_proxy()
    {
        await using var host = Host();

        var response = await host.SendSignedInAsync(HttpMethod.Get, AdminReport, await ModeratorTokenAsync(host));

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task The_worker_purges_counts_older_than_90_indian_days()
    {
        var clock = new TestClock();
        var today = ZeroResultLog.IndianDayOf(clock.UtcNow);
        var (kept, purged) = (UniqueWord(), UniqueWord());
        await InsertAsync(new CountedSearch(today.AddDays(-89), kept, null, 1),
            new CountedSearch(today.AddDays(-90), purged, null, 1));

        var cleanup = new SearchRetentionCleanup(clock, new SearchRetentionOptions());
        await using (var connection = await database.DataSource.OpenConnectionAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await cleanup.HandleAsync(new JobExecution(Guid.CreateVersion7(), cleanup.JobType, "{}", 1, null,
                connection, transaction), CancellationToken.None);
            await transaction.CommitAsync();
        }

        Assert.Single(await CountsOfAsync(kept));
        Assert.Empty(await CountsOfAsync(purged));
    }

    [Fact]
    public async Task The_privacy_canarys_searches_are_answered_but_neither_counted_nor_kept_in_history()
    {
        // ST-082 design §11: the canary's requests carry a secret header; insights and history must not see them.
        await using var host = Host(("PrivacyCanary:Marker", "cnry-7Rk2Wq9Lm4Xz8Pv3Ts6Hd1Jb"),
            ("PrivacyCanary:RequestKey", CanaryKey));
        var (canaryWord, guessWord) = (UniqueWord(), UniqueWord());
        var signedIn = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        await TurnOnHistoryAsync(StaffFactorSteps.UserIdOf(signedIn));

        await CanarySearchAsync(host, null, $"/v1/search?q={canaryWord}&{NearKoramangala}", CanaryKey);
        await CanarySearchAsync(host, AuthTestHost.AccessTokenOf(signedIn),
            $"/v1/search?q={canaryWord}&{NearKoramangala}", CanaryKey);
        await CanarySearchAsync(host, null, $"/v1/search?q={guessWord}&{NearKoramangala}", "a-guessed-key");

        Assert.Empty(await CountsOfAsync(canaryWord));
        Assert.Single(await CountsOfAsync(guessWord));
        Assert.Empty(await QueryAsync<string>(
            "SELECT query_text FROM engagement.search_history WHERE query_text LIKE @word || '%'",
            new { word = canaryWord }));
    }

    private const string CanaryKey = "integration-test-canary-request-key-0123456789";

    private async Task TurnOnHistoryAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO engagement.search_history_settings (user_id, is_recording_enabled) VALUES (@userId, true)
            ON CONFLICT (user_id) DO UPDATE SET is_recording_enabled = true
            """, new { userId });
    }

    private static async Task CanarySearchAsync(AuthTestHost host, string? token, string url, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Canary-Key", key);
        if (token is not null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        var response = await host.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// With time for every search and its count, guests who may search in bursts, and every locality shown however few
    /// its searches or days (<see cref="ZeroResultReportHidingTests"/> test the hiding rule at its real settings).
    /// </summary>
    private AuthTestHost Host(params (string Key, string Value)[] settings) =>
        new(database, settings: UnhurriedSearch.Settings([("RateLimiting:Guest:BurstRequests", "500"),
            ("Search:ZeroResults:ReportMinimumCount", "1"), ("Search:ZeroResults:ReportMinimumDaysForLocalities", "1"),
            .. settings]));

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

    private static async Task SearchAsync(AuthTestHost host, string? token, string url)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await AuthTestHost.ReadJsonAsync(response)).GetProperty("results").GetArrayLength());
    }

    private static async Task<JsonElement> ReportAsync(AuthTestHost host, string token, string url)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    private static List<(string? Query, Guid? LocalityId, string? LocalityName, long SearchCount)> ItemsOf(
        JsonElement report) =>
        report.GetProperty("items").EnumerateArray().Select(item => (
            item.GetProperty("normalizedQuery").GetString(),
            item.GetProperty("localityId").ValueKind == JsonValueKind.Null
                ? (Guid?)null
                : item.GetProperty("localityId").GetGuid(),
            item.GetProperty("localityName").GetString(),
            item.GetProperty("searchCount").GetInt64())).ToList();

    /// <summary>Each item's query, its filters joined by commas ("" for none) and its count.</summary>
    private static List<(string? Query, string Filters, long SearchCount)> FiltersOf(JsonElement report) =>
        report.GetProperty("items").EnumerateArray().Select(item => (
            item.GetProperty("normalizedQuery").GetString(),
            string.Join(',', item.GetProperty("filters").EnumerateArray().Select(name => name.GetString())),
            item.GetProperty("searchCount").GetInt64())).ToList();

    private async Task<List<CountedSearch>> CountsOfAsync(string word)
    {
        var rows = await QueryAsync<(DateOnly Day, string NormalizedQuery, Guid? LocalityId, int SearchCount,
            string Filters)>("""
            SELECT day, normalized_query, locality_id, search_count, array_to_string(filters, ',')
            FROM search.zero_result_searches WHERE normalized_query LIKE @word || '%'
            ORDER BY normalized_query DESC, search_count DESC, filters
            """, new { word });
        return rows.Select(row =>
            new CountedSearch(row.Day, row.NormalizedQuery, row.LocalityId, row.SearchCount, row.Filters)).ToList();
    }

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
                counted.SearchCount,
                filters = counted.Filters.Split(',', StringSplitOptions.RemoveEmptyEntries)
            });
            parameters.Add("day", counted.Day, DbType.Date);
            await connection.ExecuteAsync("""
                INSERT INTO search.zero_result_searches
                  (id, day, normalized_query, locality_id, filters, search_count, last_searched_at)
                VALUES (@id, @day, @NormalizedQuery, @LocalityId, @filters, @SearchCount, now())
                """, parameters);
        }
    }

    private async Task<List<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).ToList();
    }

    /// <summary>A word of 12 letters no seed or other test uses, so no document matches it.</summary>
    private static string UniqueWord() =>
        "zq" + string.Concat(Guid.NewGuid().ToString("N")[..10].Select(digit => (char)('a' + Convert.ToInt32(
            digit.ToString(), 16))));

    /// <summary>A counted row; <paramref name="Filters"/> are its filter names joined by commas, "" for none.</summary>
    private sealed record CountedSearch(
        DateOnly Day, string NormalizedQuery, Guid? LocalityId, int SearchCount, string Filters = "");
}
