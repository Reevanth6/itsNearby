using System.Net;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-037 (DEC-027 item 2): which catalog names a search counts, and the once-a-day check per address, name and
/// locality (design note option B). Writing the counts is covered by the integration tests.
/// </summary>
public sealed class SearchedNameCounterTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly IPAddress Home = IPAddress.Parse("49.207.1.10");
    private static readonly Guid Plumbing = Guid.Parse("0193b000-0000-7000-8000-000000000011");

    /// <summary>perf/lib/log-readers.sh counts "Could not count a search" in the API log: keep it in step.</summary>
    private const string CountFailed = "Could not count a search for a catalog name";

    private readonly FakeConnections connections = new() { Failure = new NpgsqlException("connection refused") };
    private readonly MessageLogger<SearchedNameCounter> logger = new();
    private readonly QueryVocabularyCache vocabularies =
        new(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance);

    [Fact]
    public async Task A_failure_to_count_is_logged_and_the_search_stands()
    {
        await RecordAsync(Counter(), Home, new SearchParameters { Q = "fan" }, "fan");

        Assert.Equal(1, connections.OpenCount);
        Assert.Equal([CountFailed], logger.Messages);
    }

    [Fact]
    public async Task The_same_address_tries_to_count_a_name_once_and_no_address_every_time()
    {
        var counter = Counter();

        await RecordAsync(counter, Home, new SearchParameters { Q = "fan" }, "fan");
        await RecordAsync(counter, Home, new SearchParameters { Q = "fan" }, "fan");
        await RecordAsync(counter, null, new SearchParameters { Q = "fan" }, "fan");
        await RecordAsync(counter, null, new SearchParameters { Q = "fan" }, "fan");

        Assert.Equal(3, connections.OpenCount);
    }

    [Fact]
    public async Task An_untyped_search_a_later_page_or_a_refined_search_is_not_counted()
    {
        // ST-037 §2: a later page or a search refined from saved state is the same search, already counted once.
        var counter = Counter();

        await RecordAsync(counter, null, new SearchParameters(), "");
        await RecordAsync(counter, null, new SearchParameters { Q = "fan", Cursor = "next" }, "fan");
        await RecordAsync(counter, null, new SearchParameters { Q = "fan", SearchStateId = "state" }, "fan");
        await RecordAsync(counter, null, new SearchParameters { Q = "fan" }, "fan", isUnderstood: false);

        Assert.Equal(0, connections.OpenCount);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public void An_address_counts_a_name_once_a_day_and_another_name_or_address_counts_apart()
    {
        var check = new DailyAddressCheck(maxAddressesPerDay: 100);

        Assert.True(check.IsFirstToday(Today, Home, "CATEGORY|plumbing|"));
        Assert.False(check.IsFirstToday(Today, Home, "CATEGORY|plumbing|"));
        Assert.True(check.IsFirstToday(Today, Home, "BRAND||Bosch|"));
        Assert.True(check.IsFirstToday(Today, IPAddress.Parse("49.207.1.11"), "CATEGORY|plumbing|"));
    }

    [Fact]
    public void A_new_day_forgets_yesterdays_marks_and_a_search_from_before_midnight_still_counts()
    {
        var check = new DailyAddressCheck(maxAddressesPerDay: 100);
        check.IsFirstToday(Today, Home, "name");

        Assert.True(check.IsFirstToday(Today.AddDays(1), Home, "name"));
        Assert.False(check.IsFirstToday(Today.AddDays(1), Home, "name"));
        // Began yesterday and finished after the swap: counted, never lost.
        Assert.True(check.IsFirstToday(Today, Home, "name"));
        Assert.True(check.IsFirstToday(Today, Home, "name"));
    }

    [Fact]
    public void Past_the_days_cap_and_without_an_address_every_search_counts()
    {
        // CS-42: the day's marks stay bounded; past the cap a few extra counts, never a lost one.
        var check = new DailyAddressCheck(maxAddressesPerDay: 2);
        check.IsFirstToday(Today, Home, "a");
        check.IsFirstToday(Today, Home, "b");

        Assert.True(check.IsFirstToday(Today, Home, "a"));
        Assert.True(check.IsFirstToday(Today, Home, "c"));
        Assert.True(check.IsFirstToday(Today, null, "a"));
        Assert.True(check.IsFirstToday(Today, null, "a"));
    }

    [Fact]
    public void An_ipv4_address_written_as_ipv6_is_the_same_address_and_ipv6_counts_by_its_64()
    {
        var check = new DailyAddressCheck(maxAddressesPerDay: 100);
        check.IsFirstToday(Today, Home, "name");
        check.IsFirstToday(Today, IPAddress.Parse("2401:4900:1c00:aa01::1"), "name");

        Assert.False(check.IsFirstToday(Today, IPAddress.Parse("::ffff:49.207.1.10"), "name"));
        Assert.False(check.IsFirstToday(Today, IPAddress.Parse("2401:4900:1c00:aa01:ffff::9"), "name"));
        Assert.True(check.IsFirstToday(Today, IPAddress.Parse("2401:4900:1c00:aa02::1"), "name"));
    }

    [Fact]
    public void The_hash_depends_on_the_days_key_so_no_two_days_share_a_mark()
    {
        var (monday, tuesday) = (new byte[32], new byte[32]);
        tuesday[0] = 1;

        Assert.NotEqual(DailyAddressCheck.HashOf(monday, Home, "name"),
            DailyAddressCheck.HashOf(tuesday, Home, "name"));
        Assert.Equal(DailyAddressCheck.HashOf(monday, Home, "name"), DailyAddressCheck.HashOf(monday, Home, "name"));
    }

    [Fact]
    public void A_search_counts_its_applied_category_and_brand_by_their_catalog_names()
    {
        var names = SearchedNameCounter.NamesOf(SummaryOf(
            new InterpretedCategoryName(Plumbing, "Plumbing", 0.9), new InterpretedBrandName("Bosch", 0.9)));

        Assert.Equal(
        [
            new SearchedNameCounter.SearchedName("CATEGORY", Plumbing, null),
            new SearchedNameCounter.SearchedName("BRAND", null, "Bosch")
        ], names);
    }

    [Fact]
    public void A_did_you_mean_category_an_empty_or_an_over_long_brand_is_not_counted()
    {
        var offeredOnly = SummaryOf(null, null) with
        {
            DidYouMean = new DidYouMean("CATEGORY", Plumbing, "Plumbing", 0.5)
        };
        var tooLong = new string('b', SearchedNameCounter.MaxBrandNameLength + 1);

        Assert.Empty(SearchedNameCounter.NamesOf(offeredOnly));
        Assert.Empty(SearchedNameCounter.NamesOf(SummaryOf(null, new InterpretedBrandName("", 0.9))));
        Assert.Empty(SearchedNameCounter.NamesOf(SummaryOf(null, new InterpretedBrandName(tooLong, 0.9))));
        Assert.Single(SearchedNameCounter.NamesOf(SummaryOf(null,
            new InterpretedBrandName(tooLong[..SearchedNameCounter.MaxBrandNameLength], 0.9))));
    }

    [Fact]
    public void The_same_name_in_another_locality_has_another_key()
    {
        var plumbing = new SearchedNameCounter.SearchedName("CATEGORY", Plumbing, null);

        Assert.NotEqual(SearchedNameCounter.KeyOf(plumbing, Guid.CreateVersion7()),
            SearchedNameCounter.KeyOf(plumbing, null));
    }

    private SearchedNameCounter Counter()
    {
        var options = new SearchOptions { RecordTimeoutMs = 50 };
        var writer = new BestEffortWriter(connections, options, new SearchMetrics(TestMeters.Factory));
        return new SearchedNameCounter(writer, new UuidV7Generator(),
            new SettableClock(), vocabularies, new ZeroResultLog(writer,
                new UuidV7Generator(), new SettableClock(), vocabularies, options,
                NullLogger<ZeroResultLog>.Instance), options, logger);
    }

    /// <summary>
    /// An answered page near Koramangala, understood as the Fans category when <paramref name="isUnderstood"/>.
    /// </summary>
    private async Task RecordAsync(SearchedNameCounter counter, IPAddress? address, SearchParameters parameters,
        string q, bool isUnderstood = true)
    {
        await vocabularies.GetAsync(CancellationToken.None);
        var summary = SummaryOf(isUnderstood ? new InterpretedCategoryName(Fans, "Fans", 0.9) : null, null) with
        {
            Raw = q,
            Normalized = q
        };
        var origin = new SearchPoint(12.9352, 77.6245);
        var result = new SearchResult(summary, new SearchLocation(origin, "DEVICE", 50, 5, true, "AUTO"), [], null,
            new SearchMeta("DISABLED", []), []);
        await counter.RecordAsync(address, parameters, new SearchQuery { Q = q }, result, CancellationToken.None);
    }

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(Source);
    }

    private static QuerySummary SummaryOf(InterpretedCategoryName? category, InterpretedBrandName? brand) =>
        new("bosch plumber", "bosch plumber", "en", "SERVICE", 0.9, null, category, brand, null, false);
}
