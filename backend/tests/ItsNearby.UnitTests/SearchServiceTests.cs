using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The search (ST-032; 01 §3.2 steps 9–12, 07 SR-2/SR-5, SRCH-X4) over an in-memory document store: refusals, the
/// origin, the radius (its ladder in <see cref="CandidateFinderTests"/>), pages and their caps, and the interpretation
/// sample.
/// </summary>
public sealed class SearchServiceTests
{
    private readonly FakeDocumentStore store = new();
    private readonly SettableClock clock = new();
    private readonly TestBranchCards branchCards = new();
    private readonly TestOfferCardPrices offerPrices = new();
    private readonly TestRentalCards rentals = new();
    private readonly TestSeriousReports seriousReports = new();
    private readonly FakeConnections connections = new() { Failure = new NpgsqlException("The database is down.") };
    private readonly MessageLogger<QueryInterpretationLog> logger = new();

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
    public async Task A_place_in_the_query_turned_off_needs_an_origin_and_searches_from_it() // DEC-026 item 4
    {
        var placeOff = new SearchQuery { Q = "plumber in whitefield", QueryPlace = QueryPlaceChoice.Off };

        var withoutOrigin = await SearchAsync(placeOff);
        var fromOrigin = await SearchAsync(placeOff with { Lat = Origin.Lat, Lon = Origin.Lon });

        Assert.Equal(
            (400, "lat and lon, or localityId, are required unless the query names a place and queryPlace isn't OFF."),
            (ErrorOf(withoutOrigin).Status, ErrorOf(withoutOrigin).Message));
        Assert.Equal("DEVICE", fromOrigin.Result!.Location.OriginSource);
        Assert.Null(fromOrigin.Result.Query.InterpretedLocation);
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
        store.Documents = Offers(30);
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
    public async Task A_manual_radius_is_searched_as_it_is()
    {
        // LOC-03.4: a radius the user picks is never expanded.
        var outcome = await SearchAsync(Near() with { RadiusKm = 2 });

        Assert.Equal([2], store.ReadRadiiKm);
        Assert.Equal((2, "MANUAL"), (outcome.Result!.Location.RadiusKm, outcome.Result.Location.RadiusMode));
    }

    [Fact]
    public async Task Without_auto_expansion_the_first_ring_is_searched()
    {
        await SearchAsync(Near() with { AutoExpand = false });

        Assert.Equal([5], store.ReadRadiiKm);
        Assert.Empty(store.CountedRadiiKm);
    }

    [Fact]
    public async Task A_search_answers_at_the_radius_the_ladder_reached()
    {
        // LOC-03.1: nothing within 20 km, so the last ring, and the answer says it expanded from the first.
        store.Documents = [Offer(distanceKm: 30)];

        var outcome = await SearchAsync(Near());

        Assert.Equal((50, 5), (outcome.Result!.Location.RadiusKm, outcome.Result.Location.RadiusExpandedFromKm));
        Assert.Single(outcome.Result.Results);
    }

    [Fact]
    public async Task A_search_the_database_is_too_busy_for_is_refused_with_when_to_try_again()
    {
        // DEC-025 item 2. Nothing was found out, so nothing is sampled either.
        store.HoldOpen = EndlessWork.UntilCancelledAsync;
        var options = Options(change => (change.ConnectionWaitMs, change.BusyRetryAfterSeconds) = (20, 7));

        var outcome = await SearchAsync(Near(), options, sampleEverything: true);

        Assert.Equal((ErrorCodes.DependencyUnavailable, "Search is busy right now. Try again in a moment.", 503),
            ErrorOf(outcome));
        Assert.Equal(7, outcome.Error!.RetryAfterSeconds);
        Assert.Equal(0, connections.OpenCount);
    }

    [Fact]
    public async Task Pages_follow_each_other_from_one_ranking_at_the_first_page_radius()
    {
        // 07 SR-5: page 2 reuses page 1's radius (it doesn't climb the ladder again) and moment, so nothing repeats or
        // is skipped.
        store.Documents = Offers(25, nearestKm: 6);
        var firstPage = (await SearchAsync(Near())).Result!;
        clock.UtcNow = Now.AddMinutes(5);

        var secondPage = (await SearchAsync(Near() with { Cursor = firstPage.NextCursor, Limit = 10 })).Result!;

        Assert.Equal(20, firstPage.Results.Count);
        Assert.Equal(5, secondPage.Results.Count);
        Assert.Null(secondPage.NextCursor);
        Assert.Equal([5, 10, 10], store.ReadRadiiKm);
        Assert.Equal(store.Documents.Select(document => document.Id).Order(),
            firstPage.Results.Concat(secondPage.Results).Select(card => card.OfferId!.Value).Order());
    }

    [Fact]
    public async Task A_result_whose_branch_is_no_longer_public_is_left_out_and_the_next_page_follows_it()
    {
        // 07 SR-2 step 4, security review ST-040 S-6: a branch unpublished since it was indexed has no card, and the
        // cursor continues after the last ranked result (here the hidden 4th), so nothing repeats or is skipped.
        store.Documents = Offers(6);
        branchCards.NotPublic.UnionWith([store.Documents[2].BranchId, store.Documents[3].BranchId]);

        var firstPage = (await SearchAsync(Near() with { Limit = 4 })).Result!;
        var secondPage = (await SearchAsync(Near() with { Limit = 4, Cursor = firstPage.NextCursor })).Result!;

        Assert.Equal([store.Documents[0].Id, store.Documents[1].Id], firstPage.Results.Select(card => card.OfferId));
        Assert.Equal([store.Documents[4].Id, store.Documents[5].Id], secondPage.Results.Select(card => card.OfferId));
        Assert.DoesNotContain(firstPage.Results.Concat(secondPage.Results),
            card => branchCards.NotPublic.Contains(card.BranchId));
    }

    [Fact]
    public async Task A_page_asks_for_its_branch_details_once_at_the_moment_its_filters_used()
    {
        // ST-040 slice 2: one request per page, each branch once; the cards' open now is read at the filters' moment.
        var offers = Offers(3);
        store.Documents = [.. offers, offers[0] with { Id = Guid.CreateVersion7(), DistanceKm = 0.05 }];

        var page = (await SearchAsync(Near())).Result!;

        var request = Assert.Single(branchCards.Requests);
        Assert.Equal(offers.Select(offer => offer.BranchId).Order(), request.Order());
        Assert.Equal([Now], branchCards.Moments);
        Assert.All(page.Results, card => Assert.Equal(TestBranchCards.Name, card.Name));
    }

    [Fact]
    public async Task A_page_reads_the_price_details_of_its_offers_only_and_its_cards_show_them()
    {
        // ST-060 design §13.6, A-13: one read for the page's offers, never for a branch's card.
        var offers = Offers(2).Select(offer => offer with { PriceType = "STARTING_AT", PriceAmount = 299 }).ToList();
        var branch = Branch(distanceKm: 0.5, matchesTitle: true);
        store.Documents = [.. offers, branch];
        offerPrices.Prices[offers[0].Id] = new OfferPriceDetails(999, "month", null, null);

        var page = (await SearchAsync(Near())).Result!;

        var request = Assert.Single(offerPrices.Requests);
        Assert.Equal(offers.Select(offer => offer.Id).Order(), request.Order());
        Assert.Equal((999m, "month"), (page.Results.Single(card => card.OfferId == offers[0].Id).Price!.MaxAmount,
            page.Results.Single(card => card.OfferId == offers[0].Id).Price!.Unit));
        Assert.Contains(page.Results, card => card.BranchId == branch.BranchId && card.OfferId is null);
    }

    [Fact]
    public async Task A_page_asks_for_its_rentals_once_and_shows_them_in_the_order_it_ranked()
    {
        // ST-112, DEC-088: what a rental reads as is asked at the page's moment, and moves no card.
        var offers = Offers(3);
        var branch = Branch(distanceKm: 0.5, matchesTitle: true);
        store.Documents = [.. offers, branch];
        var before = (await SearchAsync(Near())).Result!.Results.Select(card => card.OfferId).ToList();
        rentals.Requests.Clear();
        var due = new DateOnly(2027, 1, 3);
        rentals.Rentals[offers[0].Id] = new RentalCard(
            new RentalAvailabilityDto("UNAVAILABLE", null, Now.AddDays(-9), null), null, null, []);
        rentals.Rentals[offers[1].Id] = new RentalCard(
            new RentalAvailabilityDto("FROM_DATE", due, Now.AddDays(-1), null), 2, "DAY", ["ID_PROOF"]);

        var page = (await SearchAsync(Near())).Result!;

        var (asked, moment) = Assert.Single(rentals.Requests);
        Assert.Equal(offers.Select(offer => offer.Id).Order(), asked.Select(offer => offer.OfferId).Order());
        Assert.Equal(Now, moment);
        Assert.Equal(before, page.Results.Select(card => card.OfferId));
        CardRental? RentalOf(Guid id) => page.Results.Single(card => card.OfferId == id).Rental;
        Assert.Equal(("UNAVAILABLE", null), (RentalOf(offers[0].Id)!.State, RentalOf(offers[0].Id)!.Minimum));
        var later = RentalOf(offers[1].Id)!;
        Assert.Equal(("FROM_DATE", due, Now.AddDays(-1), 2, "DAY"), (later.State, later.AvailableFrom,
            later.ConfirmedAt, later.Minimum, later.MinimumPeriod));
        Assert.Equal(["ID_PROOF"], later.Papers);
        Assert.Null(RentalOf(offers[2].Id));
        Assert.All(page.Results.Where(card => card.OfferId is null), card => Assert.Null(card.Rental));
    }

    [Fact]
    public async Task A_guests_page_reads_no_phones_and_asks_for_sign_in()
    {
        // ADR-12, API-21.0 (ST-041): the cards' read is asked for no phone.
        store.Documents = Offers(2);

        var page = (await SearchAsync(Near())).Result!;

        Assert.Equal([false], branchCards.PhoneRequests);
        Assert.All(page.Results, card => Assert.Equal(("SIGN_IN_REQUIRED", null),
            (card.ContactAccess, card.PrimaryPhone)));
    }

    [Fact]
    public async Task A_signed_in_callers_page_reads_phones_in_the_cards_own_request()
    {
        // Architect review ST-041: in the hydration round trip, not a read of its own.
        store.Documents = Offers(2);

        var page = (await SearchAsync(Near(), contactViewer: Guid.CreateVersion7())).Result!;

        Assert.Equal([true], branchCards.PhoneRequests);
        Assert.All(page.Results, card => Assert.Equal(("AVAILABLE", branchCards.PrimaryPhone),
            (card.ContactAccess, card.PrimaryPhone)));
    }

    [Fact]
    public async Task A_page_that_ends_the_results_has_no_next_cursor()
    {
        store.Documents = Offers(3);

        var page = (await SearchAsync(Near())).Result!;

        Assert.Equal(3, page.Results.Count);
        Assert.Null(page.NextCursor);
        Assert.Null((await SearchAsync(Near() with { Q = "nothing" }, emptyStore: true)).Result!.NextCursor);
    }

    [Fact]
    public async Task A_guest_sees_up_to_the_guest_cap_and_then_is_asked_to_sign_in()
    {
        // SRCH-X4: guests 200 results (here 5), then 401 sign_in_required.
        store.Documents = Offers(12);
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
        store.Documents = Offers(12);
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
        store.Documents = Offers(12);
        var options = CappedOptions();
        var atCap = Tokens(clock, options).WriteCursor(new SearchCursor(SearchTokens.RequestHashOf(Near()), 5, Now,
            new ResultPosition(ResultPlace.NamedOffer, 0, 1, 0, Guid.Empty, Guid.Empty), ReturnedCount: 8));

        var page = (await SearchAsync(Near() with { Cursor = atCap, IsSignedIn = true }, options)).Result!;

        Assert.Empty(page.Results);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    public async Task A_first_page_with_a_query_may_be_sampled_and_later_pages_and_browses_never_are()
    {
        // 03 §3.13: the sample is best effort; a failed write is logged and the search still answers.
        store.Documents = Offers(25);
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
    public async Task The_privacy_canarys_search_is_answered_and_never_sampled()
    {
        // ST-082 design §11: the canary's searches stay out of the interpretation samples.
        store.Documents = Offers(3);

        var outcome = await SearchAsync(Near() with { IsCanary = true }, sampleEverything: true);

        Assert.NotNull(outcome.Result);
        Assert.Equal(0, connections.OpenCount);
    }

    [Theory]
    [InlineData("ceiling fan 98450 12345")]
    [InlineData("ceiling fan ramesh@okaxis")]
    [InlineData("ceiling fan ramesh@example.com")]
    public async Task A_search_that_holds_a_persons_number_or_address_is_answered_and_never_sampled(string text)
    {
        // 05 §4: the sample keeps the words typed for 30 days, so such a search isn't kept at all.
        store.Documents = Offers(3);

        var outcome = await SearchAsync(Near() with { Q = text }, sampleEverything: true);

        Assert.NotNull(outcome.Result);
        Assert.Equal(0, connections.OpenCount);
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
        store.Documents = [Branch()];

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

    [Fact]
    public async Task A_search_whose_words_cannot_be_read_is_answered_with_a_plain_keyword_search()
    {
        // 07 SR-7: the same words, no category, place or offer of another search, from the origin sent.
        store.Documents = Offers(1);
        interpret = (_, _, _, _) => throw new InvalidOperationException("the parser broke");

        var outcome = await SearchAsync(Near());

        Assert.Null(outcome.Error);
        Assert.Single(outcome.Result!.Results);
        Assert.Equal(["ceiling", "fan"], store.LastPlan!.TypedKeywords);
        Assert.Empty(store.LastPlan.Categories);
        Assert.Equal("MIXED", outcome.Result.Query.Intent);
        Assert.Equal("DEVICE", outcome.Result.Location.OriginSource);
    }

    [Fact]
    public async Task Words_that_cannot_be_read_name_no_place_so_a_search_without_an_origin_asks_for_one()
    {
        interpret = (_, _, _, _) => throw new InvalidOperationException("the parser broke");

        var outcome = await SearchAsync(new SearchQuery { Q = "plumber in whitefield" });

        Assert.Equal(400, ErrorOf(outcome).Status);
    }

    [Fact]
    public async Task A_later_page_asks_for_the_reports_of_the_moment_its_first_page_was_ranked()
    {
        // DEC-104 item 2: so a case whose time runs out in between moves nothing. A case that becomes serious or is
        // decided in between counts at once, as any document that changes between two pages does.
        store.Documents = [.. Offers(3).Select(offer => offer with { IsVerifiedProvider = true })];
        var first = await SearchAsync(Near() with { Limit = 1 });
        var reported = first.Result!.Results.Single().OfferId!.Value;

        clock.UtcNow = Now.AddMinutes(5);
        seriousReports.Subjects = [reported];
        var page = await SearchAsync(Near() with { Limit = 1, Cursor = first.Result.NextCursor });
        var again = await SearchAsync(Near());

        Assert.Equal([Now, Now, Now.AddMinutes(5)], seriousReports.AskedAt);
        Assert.NotEqual(reported, page.Result!.Results.Single().OfferId);
        Assert.Equal(reported, again.Result!.Results[^1].OfferId);
    }

    private static SearchQuery Near() => new() { Q = "ceiling fan", Lat = Origin.Lat, Lon = Origin.Lon };

    private static SearchOptions CappedOptions() => Options(change => change.Paging = new SearchPaging
    {
        DefaultLimit = 3,
        MaxLimit = 50,
        GuestMaxResults = 5,
        SignedInMaxResults = 8
    });

    private static List<SearchCandidate> Offers(int count, double nearestKm = 0) =>
        [.. Enumerable.Range(0, count).Select(index => Offer(distanceKm: nearestKm + (0.1 * index)))];

    private static (string Code, string Message, int Status) ErrorOf(SearchOutcome outcome) =>
        (outcome.Error!.Code, outcome.Error.Message, outcome.Error.Status);

    private Task<SearchOutcome> SearchAsync(SearchQuery query, SearchOptions? options = null,
        bool sampleEverything = false, bool emptyStore = false, Guid? contactViewer = null)
    {
        if (emptyStore) store.Documents = [];
        return Service(options, sampleEverything).SearchAsync(query, Task.FromResult(contactViewer),
            CancellationToken.None);
    }

    private SearchService Service(SearchOptions? options = null, bool sampleEverything = false)
    {
        options ??= Options();
        store.Options = options;
        var metrics = new SearchMetrics(TestMeters.Factory);
        var interpretationLog = new QueryInterpretationLog(new BestEffortWriter(connections, options, metrics),
            new UuidV7Generator(), options, logger)
        {
            NextSample = () => sampleEverything ? 0 : 1
        };
        var collaborators = new SearchCollaborators(options, Tokens(clock, options), new SearchRanker(options),
            new SearchResults(options, new TestFlags()), interpretationLog, clock, branchCards, offerPrices, rentals,
            seriousReports);
        var reader = new QueryReader(new SearchQueryOptions(), metrics, NullLogger<QueryReader>.Instance)
        {
            Interpret = interpret
        };
        return new SearchService(Vocabularies, reader,
            new CandidateFinder(store, options, metrics, NullLogger<CandidateFinder>.Instance), collaborators);
    }

    /// <summary>What reads the words; a test replaces it to make the reading fail.</summary>
    private Func<string, QueryVocabulary, SearchQueryOptions, QueryPlaceChoice?, QueryInterpretation> interpret =
        QueryInterpreter.Interpret;

    private static readonly QueryVocabularyCache Vocabularies =
        new(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance);

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(TestVocabulary.Source);
    }
}
