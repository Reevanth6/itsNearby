using System.Collections.Concurrent;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The search (ST-032; 01 §3.2 steps 9–12, 07 SR-2/SR-5/SR-7, SRCH-X4) over an in-memory document store: refusals,
/// the origin, the radius (probe then rank), pages and their caps, and the interpretation sample.
/// </summary>
public sealed class SearchServiceTests
{
    private readonly FakeDocumentStore store = new();
    private readonly SettableClock clock = new();
    private readonly FailingConnections connections = new();
    private readonly RecordingLogger logger = new();

    [Fact]
    public void An_outcome_is_always_a_page_or_an_error_whichever_provider_builds_it()
    {
        // ADR-05: the contract holds at run time, so a provider passing a null can't make IsAnswered lie.
        Assert.Throws<ArgumentNullException>(() => SearchOutcome.Of(null!));
        Assert.Throws<ArgumentNullException>(() => SearchOutcome.Refused(null!));
    }

    [Fact]
    public async Task A_search_needs_a_query_or_a_category()
    {
        var outcome = await SearchAsync(new SearchQuery { Lat = Origin.Lat, Lon = Origin.Lon });

        Assert.Equal((ErrorCodes.ValidationFailed, "q or categoryId is required.", 400), ErrorOf(outcome));
    }

    [Fact]
    public async Task A_search_without_an_origin_is_refused_unless_the_query_names_a_place()
    {
        // DEC-016: the client asks for an area first; SRCH-03.1: a place in the query is an origin.
        var outcome = await SearchAsync(new SearchQuery { Q = "plumber" });
        var withPlace = await SearchAsync(new SearchQuery { Q = "plumber in whitefield" });

        Assert.Equal(400, ErrorOf(outcome).Status);
        Assert.StartsWith("lat and lon, or localityId", ErrorOf(outcome).Message);
        Assert.NotNull(withPlace.Result);
    }

    [Fact]
    public async Task Unknown_localities_and_categories_are_refused()
    {
        var unknownLocality = await SearchAsync(new SearchQuery { Q = "fan", LocalityId = Guid.CreateVersion7() });
        var unknownCategory = await SearchAsync(Near() with
        {
            Filters = new SearchFilters { CategoryId = Guid.CreateVersion7() }
        });

        Assert.Equal("localityId is not a known locality.", ErrorOf(unknownLocality).Message);
        Assert.Equal("categoryId is not a known category.", ErrorOf(unknownCategory).Message);
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("")]
    public async Task A_cursor_that_is_not_one_is_refused(string cursor)
    {
        var outcome = await SearchAsync(Near() with { Cursor = cursor });

        Assert.Equal((ErrorCodes.InvalidCursor, 400), (ErrorOf(outcome).Code, ErrorOf(outcome).Status));
    }

    [Fact]
    public async Task A_cursor_from_another_search_is_refused()
    {
        store.Candidates = Offers(30);
        var firstPage = (await SearchAsync(Near())).Result!;

        var outcome = await SearchAsync(Near() with { Q = "table fan", Cursor = firstPage.NextCursor });

        Assert.Equal(ErrorCodes.InvalidCursor, ErrorOf(outcome).Code);
    }

    [Fact]
    public async Task A_place_in_the_query_is_the_origin_over_the_device_location()
    {
        // SRCH-03.1: "plumber in Whitefield" from Koramangala searches around Whitefield.
        var outcome = await SearchAsync(Near() with { Q = "plumber in whitefield" });

        Assert.Equal((12.9698, 77.75), (store.LastPlan!.OriginLat, store.LastPlan.OriginLon));
        Assert.Equal("QUERY_TEXT", outcome.Result!.Location.OriginSource);
    }

    [Fact]
    public async Task A_chosen_locality_is_the_origin_and_otherwise_the_device_location()
    {
        var manual = await SearchAsync(new SearchQuery { Q = "fan", LocalityId = TestVocabulary.HsrLayout });
        Assert.Equal((12.9116, 77.6474), (store.LastPlan!.OriginLat, store.LastPlan.OriginLon));
        Assert.Equal("MANUAL", manual.Result!.Location.OriginSource);

        var device = await SearchAsync(Near());
        Assert.Equal((Origin.Lat, Origin.Lon), (store.LastPlan.OriginLat, store.LastPlan.OriginLon));
        Assert.Equal("DEVICE", device.Result!.Location.OriginSource);
    }

    [Fact]
    public async Task A_manual_radius_is_searched_as_it_is_without_a_probe()
    {
        // LOC-03.4: a radius the user picks is never expanded.
        var outcome = await SearchAsync(Near() with { RadiusKm = 2 });

        Assert.Equal([2], store.SearchedRadii);
        Assert.Equal(0, store.ProbeCount);
        Assert.Equal("MANUAL", outcome.Result!.Location.RadiusMode);
    }

    [Fact]
    public async Task Without_auto_expansion_the_first_ring_is_searched()
    {
        await SearchAsync(Near() with { AutoExpand = false });

        Assert.Equal([5], store.SearchedRadii);
        Assert.Equal(0, store.ProbeCount);
    }

    [Theory]
    [InlineData(10, 0, 5)]   // 10 first-party results in the first ring: stop there
    [InlineData(4, 3, 5)]    // 3 exact offers are enough too
    [InlineData(9, 2, 10)]   // neither: the next ring has enough
    public async Task The_ladder_stops_at_the_first_ring_with_enough_results(int firstPartyCount, int exactCount,
        int expectedRadiusKm)
    {
        // LOC-03.1, 07 SR-2.
        store.Rings = [new RingCount(5, firstPartyCount, exactCount), new RingCount(10, 10, 0),
            new RingCount(20, 10, 3), new RingCount(50, 10, 3)];

        var outcome = await SearchAsync(Near());

        Assert.Equal([expectedRadiusKm], store.SearchedRadii);
        Assert.Equal([5, 10, 20, 50], store.ProbedRadii);
        Assert.Equal(expectedRadiusKm, outcome.Result!.Location.RadiusKm);
    }

    [Fact]
    public async Task A_sparse_area_is_searched_at_the_last_ring()
    {
        store.Rings = [new RingCount(5, 0, 0), new RingCount(10, 1, 0), new RingCount(20, 2, 1),
            new RingCount(50, 5, 2)];

        var outcome = await SearchAsync(Near());

        Assert.Equal((50, 5), (outcome.Result!.Location.RadiusKm, outcome.Result.Location.RadiusExpandedFromKm));
    }

    [Fact]
    public async Task A_slow_probe_is_abandoned_and_the_search_runs_at_10_km()
    {
        // 07 SR-7: the probe gets 200 ms; past that, the search runs at the fallback radius.
        store.HoldProbe = probeCancelled => Task.Delay(Timeout.Infinite, probeCancelled);

        var outcome = await SearchAsync(Near(), Options(change => change.ProbeTimeoutMs = 20));

        Assert.Equal([10], store.SearchedRadii);
        Assert.Equal(10, outcome.Result!.Location.RadiusKm);
        // perf/run.sh counts "Search probe passed" in the API log: keep the text in step with it.
        Assert.Contains(logger.Messages, message => message.StartsWith("Search probe passed 20 ms; searching at 10 km",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_search_the_caller_cancels_during_the_probe_is_cancelled_not_answered()
    {
        using var callerCancels = new CancellationTokenSource();
        store.HoldProbe = async probeCancelled =>
        {
            await callerCancels.CancelAsync();
            await Task.Delay(Timeout.Infinite, probeCancelled);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Service().SearchAsync(Near(), callerCancels.Token));
        Assert.Empty(store.SearchedRadii);
    }

    [Fact]
    public async Task Pages_follow_each_other_from_one_ranking_at_the_first_page_radius()
    {
        // 07 SR-5: page 2 reuses page 1's radius (no new probe) and moment, so nothing repeats or is skipped.
        store.Candidates = Offers(25);
        store.Rings = [new RingCount(5, 0, 0), new RingCount(10, 10, 0)];
        var firstPage = (await SearchAsync(Near())).Result!;
        clock.UtcNow = Now.AddMinutes(5);
        store.Rings = [new RingCount(5, 10, 10)];

        var secondPage = (await SearchAsync(Near() with { Cursor = firstPage.NextCursor, Limit = 10 })).Result!;

        Assert.Equal(20, firstPage.Results.Count);
        Assert.Equal(5, secondPage.Results.Count);
        Assert.Null(secondPage.NextCursor);
        Assert.Equal([10, 10], store.SearchedRadii);
        Assert.Equal(1, store.ProbeCount);
        Assert.Equal(store.Candidates.Select(candidate => candidate.Id).Order(),
            firstPage.Results.Concat(secondPage.Results).Select(card => card.OfferId!.Value).Order());
    }

    [Fact]
    public async Task A_page_that_ends_the_results_has_no_next_cursor()
    {
        store.Candidates = Offers(3);

        var page = (await SearchAsync(Near())).Result!;

        Assert.Equal(3, page.Results.Count);
        Assert.Null(page.NextCursor);
        Assert.Null((await SearchAsync(Near() with { Q = "nothing" }, emptyStore: true)).Result!.NextCursor);
    }

    [Fact]
    public async Task A_guest_sees_up_to_the_guest_cap_and_then_is_asked_to_sign_in()
    {
        // SRCH-X4: guests 200 results (here 5), then 401 sign_in_required.
        store.Candidates = Offers(12);
        var options = CappedOptions();

        var first = (await SearchAsync(Near() with { Limit = 3 }, options)).Result!;
        var second = (await SearchAsync(Near() with { Limit = 3, Cursor = first.NextCursor }, options)).Result!;
        var refused = await SearchAsync(Near() with { Limit = 3, Cursor = second.NextCursor }, options);

        Assert.Equal((3, 2), (first.Results.Count, second.Results.Count));
        Assert.NotNull(second.NextCursor);
        Assert.Equal((ErrorCodes.SignInRequired, 401), (ErrorOf(refused).Code, ErrorOf(refused).Status));
    }

    [Fact]
    public async Task A_guest_who_signs_in_continues_to_the_signed_in_cap_where_the_results_end()
    {
        // SRCH-X4: signed-in users 1,000 (here 8), then no next cursor.
        store.Candidates = Offers(12);
        var options = CappedOptions();
        var guestPage = (await SearchAsync(Near() with { Limit = 5 }, options)).Result!;

        var signedIn = Near() with { Limit = 5, Cursor = guestPage.NextCursor, IsSignedIn = true };
        var lastPage = (await SearchAsync(signedIn, options)).Result!;

        Assert.Equal(3, lastPage.Results.Count);
        Assert.Null(lastPage.NextCursor);
    }

    [Fact]
    public async Task A_cursor_already_at_the_cap_returns_nothing_more()
    {
        store.Candidates = Offers(12);
        var options = CappedOptions();
        var atCap = Tokens(clock, options).WriteCursor(SearchTokens.RequestHashOf(Near()), 5, Now,
            new ResultPosition(0, 0, 1, 0, Guid.Empty, Guid.Empty), returnedCount: 8);

        var page = (await SearchAsync(Near() with { Cursor = atCap, IsSignedIn = true }, options)).Result!;

        Assert.Empty(page.Results);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task A_first_page_with_a_query_may_be_sampled_and_later_pages_and_browses_never_are()
    {
        // 03 §3.13: the sample is best effort; a failed write is logged and the search still answers.
        store.Candidates = Offers(25);
        var firstPage = await SearchAsync(Near(), sampleEverything: true);
        await SearchAsync(Near() with { Cursor = firstPage.Result!.NextCursor }, sampleEverything: true);
        await SearchAsync(new SearchQuery
        {
            Lat = Origin.Lat,
            Lon = Origin.Lon,
            Filters = new SearchFilters { CategoryId = TestVocabulary.Fans }
        }, sampleEverything: true);

        Assert.NotNull(firstPage.Result);
        Assert.Equal(1, connections.OpenCount);
        Assert.Contains("Could not keep a query interpretation sample", logger.Messages);
    }

    [Fact]
    public async Task Searches_outside_the_sample_write_nothing()
    {
        await SearchAsync(Near());

        Assert.Equal(0, connections.OpenCount);
    }

    [Fact]
    public async Task A_category_browse_plans_the_category_tree_and_ranks_its_branches_as_potential_sellers()
    {
        // 01 §3.3: browsing a product category, a branch filed under it "may sell" it.
        store.Candidates = [Branch()];

        var outcome = await SearchAsync(new SearchQuery
        {
            Lat = Origin.Lat,
            Lon = Origin.Lon,
            Filters = new SearchFilters { CategoryId = TestVocabulary.Fans }
        });

        Assert.True(store.LastPlan!.IsBrowse);
        Assert.Equal([TestVocabulary.Fans], store.LastPlan.FilterCategoryIds);
        Assert.Equal("POTENTIAL_SELLER", Assert.Single(outcome.Result!.Results).ResultKind);
        Assert.Equal("CATEGORY_BROWSE", outcome.Result.Query.Intent);
    }

    private static SearchQuery Near() => new() { Q = "ceiling fan", Lat = Origin.Lat, Lon = Origin.Lon };

    private static SearchOptions CappedOptions() => Options(change => change.Paging = new SearchPaging
    {
        DefaultLimit = 3,
        MaxLimit = 50,
        GuestMaxResults = 5,
        SignedInMaxResults = 8
    });

    private static List<SearchCandidate> Offers(int count) =>
        [.. Enumerable.Range(0, count).Select(index => Offer(distanceKm: 0.1 * index))];

    private static (string Code, string Message, int Status) ErrorOf(SearchOutcome outcome) =>
        (outcome.Error!.Code, outcome.Error.Message, outcome.Error.Status);

    private Task<SearchOutcome> SearchAsync(SearchQuery query, SearchOptions? options = null,
        bool sampleEverything = false, bool emptyStore = false)
    {
        if (emptyStore) store.Candidates = [];
        return Service(options, sampleEverything).SearchAsync(query, CancellationToken.None);
    }

    private SearchService Service(SearchOptions? options = null, bool sampleEverything = false)
    {
        options ??= Options();
        var interpretationLog = new QueryInterpretationLog(connections, new UuidV7Generator(), options,
            logger.For<QueryInterpretationLog>())
        {
            NextSample = () => sampleEverything ? 0 : 1
        };
        var collaborators = new SearchCollaborators(options, Tokens(clock, options), new SearchRanker(options),
            new SearchResults(options, new TestFlags()), interpretationLog, clock, logger.For<SearchService>());
        return new SearchService(Vocabularies, new SearchQueryOptions(), store, collaborators);
    }

    private static readonly QueryVocabularyCache Vocabularies =
        new(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance);

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(TestVocabulary.Source);
    }

    private sealed class FakeDocumentStore : ISearchDocumentStore
    {
        public List<SearchCandidate> Candidates { get; set; } = [];

        public IReadOnlyList<RingCount> Rings { get; set; } = [];

        /// <summary>Runs inside the probe, with the probe's own cancellation.</summary>
        public Func<CancellationToken, Task>? HoldProbe { get; set; }

        public SearchPlan? LastPlan { get; private set; }

        public List<int> SearchedRadii { get; } = [];

        public List<int> ProbedRadii { get; } = [];

        public int ProbeCount { get; private set; }

        public async Task<IReadOnlyList<RingCount>> ProbeAsync(SearchPlan plan, IReadOnlyList<int> radiiKm,
            CancellationToken ct)
        {
            ProbeCount++;
            ProbedRadii.AddRange(radiiKm);
            if (HoldProbe is { } hold) await hold(ct);
            return Rings;
        }

        public Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(SearchPlan plan, int radiusKm,
            CancellationToken ct)
        {
            LastPlan = plan;
            SearchedRadii.Add(radiusKm);
            return Task.FromResult<IReadOnlyList<SearchCandidate>>(Candidates);
        }
    }

    /// <summary>A database that is down: every open fails as Npgsql fails.</summary>
    private sealed class FailingConnections : IDbConnectionFactory
    {
        private int openCount;

        public int OpenCount => openCount;

        public Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref openCount);
            throw new NpgsqlException("The database is down.");
        }
    }

    /// <summary>Keeps every message logged through it, from any logger made with <see cref="For{T}"/>.</summary>
    private sealed class RecordingLogger
    {
        private readonly ConcurrentQueue<string> messages = new();

        public List<string> Messages => [.. messages];

        public ILogger<T> For<T>() => new Logger<T>(messages);

        private sealed class Logger<T>(ConcurrentQueue<string> messages) : ILogger<T>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
        }
    }
}
