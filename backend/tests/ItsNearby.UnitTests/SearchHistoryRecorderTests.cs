using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// ENG-02, DEC-020 (ST-033): which of a signed-in user's searches go to their history, with what, and that a failure
/// to keep one never fails the search.
/// </summary>
public sealed class SearchHistoryRecorderTests
{
    private static readonly Guid User = Guid.Parse("00000000-0000-0000-0000-00000000c002");
    private static readonly Guid Jayanagar = Guid.Parse("00000000-0000-0000-0000-00000000c003");

    private readonly FakeHistory history = new();
    private readonly MessageLogger<SearchHistoryRecorder> logger = new();

    [Fact]
    public async Task A_first_page_with_typed_text_is_kept_with_its_locality_and_filters_but_no_coordinates()
    {
        var parameters = new SearchParameters
        {
            Q = "  fan  ",
            Lat = 12.9,
            Lon = 77.6,
            LocalityId = Jayanagar,
            RadiusKm = 10,
            AutoExpand = false,
            CategoryId = TestVocabulary.Fans,
            ResultKinds = ["EXACT_OFFER", "PROVIDER"],
            PriceType = ["FIXED"],
            MinPrice = 499.5m,
            MaxPrice = 2000,
            MinRating = 3.5,
            OpenNow = true,
            LiveStatus = "OPEN",
            InStockOnly = true,
            VerifiedOnly = false,
            Sort = "PRICE_LOW"
        };

        await RecordAsync(parameters, new SearchQuery { Q = "fan", Lang = "kn", LocalityId = Jayanagar });

        var kept = Assert.Single(history.Remembered);
        Assert.Equal((User, "fan", "kn", (Guid?)Jayanagar), (kept.UserId, kept.QueryText, kept.Locale,
            kept.LocalityId));
        Assert.Equal(new Dictionary<string, string>
        {
            ["radiusKm"] = "10",
            ["autoExpand"] = "false",
            ["categoryId"] = TestVocabulary.Fans.ToString(),
            ["resultKinds"] = "EXACT_OFFER,PROVIDER",
            ["priceType"] = "FIXED",
            ["minPrice"] = "499.5",
            ["maxPrice"] = "2000",
            ["minRating"] = "3.5",
            ["openNow"] = "true",
            ["liveStatus"] = "OPEN",
            ["inStockOnly"] = "true",
            ["verifiedOnly"] = "false",
            ["sort"] = "PRICE_LOW"
        }, kept.Filters);
    }

    [Fact]
    public async Task A_search_with_no_filters_is_kept_with_none()
    {
        await RecordAsync(new SearchParameters { Q = "fan", ResultKinds = [] }, new SearchQuery { Q = "fan" });

        Assert.Empty(Assert.Single(history.Remembered).Filters);
    }

    [Fact]
    public async Task Later_pages_replays_and_category_browses_are_not_kept_again()
    {
        await RecordAsync(new SearchParameters { Q = "fan", Cursor = "next" }, new SearchQuery { Q = "fan" });
        await RecordAsync(new SearchParameters { SearchStateId = "state" }, new SearchQuery { Q = "fan" });
        await RecordAsync(new SearchParameters { CategoryId = TestVocabulary.Fans }, new SearchQuery());

        Assert.Empty(history.Remembered);
    }

    [Fact]
    public async Task A_failure_to_keep_the_search_is_logged_and_the_search_stands()
    {
        history.Failure = new NpgsqlException("connection refused");

        await RecordAsync(new SearchParameters { Q = "fan" }, new SearchQuery { Q = "fan" });

        Assert.Equal(["Could not keep a search in the user's history"], logger.Messages);
    }

    [Fact]
    public async Task A_write_slower_than_the_timeout_is_abandoned_and_logged_and_the_search_stands()
    {
        // NFR-01: recording must not slow the search.
        history.IsHanging = true;

        await RecordAsync(new SearchParameters { Q = "fan" }, new SearchQuery { Q = "fan" });

        Assert.Equal(["Could not keep a search in the user's history"], logger.Messages);
    }

    [Fact]
    public async Task Runs_of_spaces_inside_the_text_are_kept_as_one_so_the_same_search_is_one_entry()
    {
        await RecordAsync(new SearchParameters { Q = "plumber  in	HSR" },
            new SearchQuery { Q = "plumber  in	HSR" });

        Assert.Equal("plumber in HSR", Assert.Single(history.Remembered).QueryText);
    }

    [Fact]
    public async Task A_cancelled_request_stops()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        history.Failure = new OperationCanceledException(cancelled.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            RecordAsync(new SearchParameters { Q = "fan" }, new SearchQuery { Q = "fan" }, cancelled.Token));
        Assert.Empty(logger.Messages);
    }

    private Task RecordAsync(SearchParameters parameters, SearchQuery query, CancellationToken ct = default) =>
        new SearchHistoryRecorder(history, new SearchOptions { HistoryRecordTimeoutMs = 50 }, logger)
            .RecordAsync(User, parameters, query, ct);

    private sealed class FakeHistory : ISearchHistory
    {
        public List<SearchToRemember> Remembered { get; } = [];

        public Exception? Failure { get; set; }

        public bool IsHanging { get; set; }

        public Task<IReadOnlyList<RecentSearch>> RecentAsync(Guid userId, CancellationToken ct) =>
            throw new InvalidOperationException("Recording never reads the history.");

        public Task RememberAsync(SearchToRemember search, CancellationToken ct)
        {
            if (IsHanging) return Task.Delay(Timeout.Infinite, ct);
            if (Failure is not null) return Task.FromException(Failure);
            Remembered.Add(search);
            return Task.CompletedTask;
        }
    }
}
