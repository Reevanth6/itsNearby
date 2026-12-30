using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.Extensions.Logging;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// How a search settles its radius and reads its candidates (LOC-03, 07 SR-2/SR-7, DEC-025): rings within the location
/// cells are read at once and counted from what was read, wider ones are counted together before one is read, and
/// everything runs over one connection. A database too busy to answer in time refuses the search.
/// </summary>
public sealed class CandidateFinderTests : IDisposable
{
    private readonly FakeDocumentStore store = new();
    private readonly MessageLogger<CandidateFinder> logger = new();
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    /// <summary>ST-082 slice 2 (from ST-084): what the search counted: (probe fallbacks, refusals).</summary>
    private (double, double) Counted() =>
        (metrics.Sum(SearchMetrics.ProbeFallbacks), metrics.Sum(SearchMetrics.Refused));

    [Theory]
    [InlineData(10, 0, 5)]  // 10 first-party results in the first ring: stop there
    [InlineData(4, 3, 5)]   // 3 exact offers are enough too
    [InlineData(7, 2, 10)]  // neither: the next ring has enough
    public async Task A_ring_within_the_cells_is_read_once_and_is_the_answer_when_it_is_enough(int branchCount,
        int offerCount, int expectedRadiusKm)
    {
        // LOC-03.1, 07 SR-2.
        store.Documents = [.. Branches(branchCount, 3), .. Offers(offerCount, 3), .. Branches(10, 8)];

        var ring = await FindAsync(Keywords);

        Assert.Equal(expectedRadiusKm, ring.RadiusKm);
        Assert.Equal(IdsWithin(expectedRadiusKm), ring.Candidates.Select(candidate => candidate.Id).Order());
        Assert.Equal(expectedRadiusKm == 5 ? [5] : [5, 10], store.ReadRadiiKm);
        Assert.Empty(store.CountedRadiiKm);
        Assert.Equal((0, 0), Counted());
    }

    [Theory]
    [InlineData(10, 15, 20)]
    [InlineData(10, 30, 50)]
    [InlineData(5, 30, 50)]  // nowhere enough: the last ring
    public async Task Wider_rings_are_counted_together_and_one_of_them_is_read(int branchCount, double kilometres,
        int expectedRadiusKm)
    {
        store.Documents = Branches(branchCount, kilometres);

        var ring = await FindAsync(Keywords);

        Assert.Equal((expectedRadiusKm, branchCount), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Equal([5, 10, expectedRadiusKm], store.ReadRadiiKm);
        Assert.Equal(["20,50"], store.CountedRadiiKm);
    }

    [Fact]
    public async Task Candidates_under_the_minimum_relevance_are_returned_but_do_not_make_a_ring_enough()
    {
        // 07 SR-2: only results of relevance 0.5 or more count.
        store.Documents = [.. Offers(12, 3, matchScore: 0.49), .. Branches(10, 8, matchScore: 0.5)];

        var ring = await FindAsync(Keywords);

        Assert.Equal((10, 22), (ring.RadiusKm, ring.Candidates.Count));
    }

    [Theory]
    [InlineData(10, 5, "5")]
    [InlineData(9, 50, "5|10|20,50")]
    public async Task A_ring_whose_candidates_were_cut_is_counted_before_it_is_passed(int relevantBranchCount,
        int expectedRadiusKm, string expectedCounts)
    {
        // The cut takes offers first, here all of them irrelevant: the relevant branches are past it.
        store.Options = Options(change => change.RankCandidateLimit = 5);
        store.Documents = [.. Offers(5, 3, matchScore: 0.4), .. Branches(relevantBranchCount, 3)];

        var ring = await FindAsync(Keywords);

        Assert.Equal((expectedRadiusKm, 5), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Equal(expectedCounts.Split('|'), store.CountedRadiiKm);
    }

    [Fact]
    public async Task A_query_of_only_a_place_reads_its_first_ring_and_counts_the_others_together()
    {
        // DEC-025: its reads are nearest first at any radius, not bound to cells, and one probe counts every ring.
        store.Documents = Branches(10, 8);

        var ring = await FindAsync(OnlyAPlace);

        Assert.Equal(10, ring.RadiusKm);
        Assert.Equal([5, 10], store.ReadRadiiKm);
        Assert.Equal(["10,20,50"], store.CountedRadiiKm);
    }

    [Fact]
    public async Task A_ladder_within_the_cells_ends_at_its_last_ring_without_a_count()
    {
        store.Options = Options(change => change.Expansion.RadiiKm = [5, 10]);
        store.Documents = Branches(2, 8);

        var ring = await FindAsync(Keywords);

        Assert.Equal((10, 2), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Empty(store.CountedRadiiKm);
    }

    [Fact]
    public async Task A_ladder_past_the_cells_is_counted_before_anything_is_read()
    {
        store.Options = Options(change => change.Expansion.CellBoundMaxKm = 2);
        store.Documents = Branches(10, 8);

        await FindAsync(Keywords);

        Assert.Equal(["5,10,20,50"], store.CountedRadiiKm);
        Assert.Equal([10], store.ReadRadiiKm);
    }

    [Fact]
    public async Task A_fixed_radius_is_read_whatever_it_holds()
    {
        // LOC-03.4 (a radius the user picks) and 07 SR-5 (later pages).
        store.Documents = Branches(10, 8);

        var ring = await FindAsync(Keywords, fixedRadiusKm: 2);

        Assert.Equal((2, 0), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Equal([2], store.ReadRadiiKm);
        Assert.Empty(store.CountedRadiiKm);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]  // only the first ring was read: 10 km is read now
    public async Task A_slow_count_is_abandoned_and_the_search_answers_at_10_km(bool isOnlyAPlace)
    {
        // 07 SR-7. A ring already read isn't read again.
        store.Options = Options(change => change.ProbeTimeoutMs = 20);
        store.Documents = [.. Branches(3, 8), .. Branches(10, 15)];
        store.HoldCount = EndlessWork.UntilCancelledAsync;

        var ring = await FindAsync(isOnlyAPlace ? OnlyAPlace : Keywords);

        Assert.Equal((10, 3), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Equal([5, 10], store.ReadRadiiKm);
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
        // perf/lib/log-readers.sh counts "Search probe passed" in the API log: keep the text in step with it.
        Assert.Equal(["Search probe passed 20 ms; searching at 10 km"], logger.Messages);
        Assert.Equal((1, 0), Counted());
    }

    [Fact]
    public async Task When_reading_used_up_the_time_the_wider_rings_are_not_counted()
    {
        store.Options = Options(change => change.ProbeTimeoutMs = 20);
        store.Documents = [.. Branches(3, 8), .. Branches(10, 15)];
        store.HoldRead = (_, _) => Task.Delay(100);

        var ring = await FindAsync(Keywords);

        Assert.Equal((10, 3), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Empty(store.CountedRadiiKm);
        Assert.Single(logger.Messages);
    }

    [Fact]
    public async Task A_slow_read_that_is_enough_is_the_answer()
    {
        // DEC-025: abandoning it would only start a wider, slower read. Nothing is lost, so nothing is logged.
        store.Options = Options(change => change.ProbeTimeoutMs = 20);
        store.Documents = Branches(10, 8);
        store.HoldRead = (_, _) => Task.Delay(100);

        var ring = await FindAsync(Keywords);

        Assert.Equal((10, 10), (ring.RadiusKm, ring.Candidates.Count));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task The_time_for_counting_starts_once_the_search_has_its_connection()
    {
        // DEC-025 item 2: under load a search waits for a connection, which says nothing about its count.
        store.Options = Options(change => change.ProbeTimeoutMs = 400);
        store.Documents = Branches(10, 15);
        store.HoldOpen = _ => Task.Delay(500);

        var ring = await FindAsync(Keywords);

        Assert.Equal(20, ring.RadiusKm);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_search_that_gets_no_connection_in_time_is_refused()
    {
        // DEC-025 item 2: searches don't pile up behind a busy database.
        store.Options = Options(change => change.ConnectionWaitMs = 20);
        store.HoldOpen = EndlessWork.UntilCancelledAsync;

        var ring = await Finder().FindAsync(Keywords, fixedRadiusKm: null, NoSecondLook, CancellationToken.None);

        Assert.Null(ring);
        Assert.Equal(0, store.OpenedCount);
        AssertRefusedBecause("Waiting for a database connection took more than 20 ms.");
    }

    [Theory]
    [InlineData(2, "2")]
    [InlineData(null, "5,10")]  // what the 5 km ring holds isn't enough, so it isn't the answer
    public async Task A_search_whose_reads_take_too_long_is_refused_and_returns_its_connection(int? fixedRadiusKm,
        string expectedReads)
    {
        store.Options = Options(LimitReadsTo100Ms);
        store.Documents = Branches(3, 1);
        store.HoldRead = (radiusKm, readCancelled) =>
            radiusKm == 5 ? Task.CompletedTask : EndlessWork.UntilCancelledAsync(readCancelled);

        var ring = await Finder().FindAsync(Keywords, fixedRadiusKm, NoSecondLook, CancellationToken.None);

        Assert.Null(ring);
        Assert.Equal(expectedReads, string.Join(',', store.ReadRadiiKm));
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
        AssertRefusedBecause("Reading the search documents took more than 100 ms.");
    }

    [Fact]
    public async Task A_count_that_goes_on_after_it_was_abandoned_ends_with_the_search_refused()
    {
        // Npgsql waits up to 2 s for Postgres to confirm a cancel. That may use up the time to read the fallback ring.
        store.Options = Options(LimitReadsTo100Ms);
        var readLimit = CancellationToken.None;
        store.HoldRead = (_, limit) =>
        {
            readLimit = limit;
            return Task.CompletedTask;
        };
        store.HoldCount = async countCancelled =>
        {
            await EndlessWork.PastAsync(readLimit);
            await EndlessWork.PastAsync(countCancelled);
            countCancelled.ThrowIfCancellationRequested();
        };

        var ring = await Finder().FindAsync(OnlyAPlace, fixedRadiusKm: null, NoSecondLook, CancellationToken.None);

        Assert.Null(ring);
        Assert.Equal([5], store.ReadRadiiKm);
        AssertRefusedBecause("Reading the search documents took more than 100 ms.");
    }

    [Fact]
    public async Task A_search_the_caller_cancels_while_counting_is_cancelled_not_answered()
    {
        using var callerCancels = new CancellationTokenSource();
        store.HoldCount = async countCancelled =>
        {
            await callerCancels.CancelAsync();
            await EndlessWork.UntilCancelledAsync(countCancelled);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Finder().FindAsync(Keywords, fixedRadiusKm: null, NoSecondLook, callerCancels.Token));

        Assert.Equal([5, 10], store.ReadRadiiKm);
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task One_connection_serves_the_whole_search_and_is_returned_even_when_a_read_fails()
    {
        store.Documents = Branches(10, 15);
        await FindAsync(Keywords);
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));

        store.HoldRead = (_, _) => throw new InvalidOperationException("The read failed.");
        await Assert.ThrowsAsync<InvalidOperationException>(() => FindAsync(Keywords));
        Assert.Equal((2, 2), (store.OpenedCount, store.DisposedCount));
    }

    private static readonly SearchPlan OnlyAPlace = new()
    {
        OriginLat = Origin.Lat,
        OriginLon = Origin.Lon,
        Keywords = [],
        TypedKeywords = [],
        Categories = [],
        FilterCategoryIds = [],
        Filters = new SearchFilters(),
        StockWindows = new Dictionary<Guid, TimeSpan>(),
        DefaultStockWindow = TimeSpan.FromHours(72),
        Now = Now
    };

    private static readonly SearchPlan Keywords = OnlyAPlace with { Keywords = [["fan"]], TypedKeywords = ["fan"] };

    private static List<SearchCandidate> Branches(int count, double kilometres, double matchScore = 0.8) =>
        [.. Enumerable.Range(0, count).Select(_ => Branch(distanceKm: kilometres, matchScore: matchScore))];

    private static List<SearchCandidate> Offers(int count, double kilometres, double matchScore = 1) =>
        [.. Enumerable.Range(0, count).Select(_ => Offer(distanceKm: kilometres, matchScore: matchScore))];

    private IEnumerable<Guid> IdsWithin(int radiusKm) =>
        store.Documents.Where(document => document.DistanceKm <= radiusKm).Select(document => document.Id).Order();

    private static void LimitReadsTo100Ms(SearchOptions options) =>
        (options.ProbeTimeoutMs, options.ReadTimeoutMs) = (50, 100);

    /// <summary>One warning, without a stack trace: while the database is busy there is one for every search.</summary>
    private void AssertRefusedBecause(string reason)
    {
        Assert.Equal([new LoggedEntry(LogLevel.Warning, $"Search refused, the database is too busy: {reason}",
            HasException: false)], logger.Entries);
        Assert.Equal((0, 1), Counted());
    }

    /// <summary>The ring of a search the database has time for.</summary>
    private async Task<SearchRing> FindAsync(SearchPlan plan, int? fixedRadiusKm = null)
    {
        var ring = await Finder().FindAsync(plan, fixedRadiusKm, NoSecondLook, CancellationToken.None);
        Assert.NotNull(ring);
        return ring;
    }

    private CandidateFinder Finder() => new(store, store.Options, new SearchMetrics(metrics.Factory), logger);
}
