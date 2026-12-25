using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// The response around the cards (ST-032; 03 §4.7): where the search looked (LOC-03.1), what the query was understood
/// as with each confidence (SRCH-03.3), the notices (01 §3.3) and the third-party status (OD-04).
/// </summary>
public sealed class SearchResultsTests
{
    private readonly SearchResults results = new(Options(), new TestFlags());

    [Fact]
    public void An_expanded_automatic_radius_reports_where_it_started_and_says_so()
    {
        // LOC-03.1: "Showing results within 20 km".
        var result = ResultOf(Answer(Scope(radiusKm: 20)));

        Assert.Equal(new SearchLocation(new SearchPoint(12.935, 77.624), "DEVICE", 20, 5, true, "AUTO"),
            result.Location);
        Assert.Equal([SearchResults.RadiusExpandedNotice], result.Notices);
    }

    [Fact]
    public void The_first_ring_and_a_manual_radius_are_not_expansions()
    {
        Assert.Equal((null, false, "AUTO"), LocationOf(Scope(radiusKm: 5)));
        Assert.Equal((null, false, "MANUAL"), LocationOf(Scope(radiusKm: 20, isManual: true)));
        Assert.Empty(ResultOf(Answer(Scope(radiusKm: 20, isManual: true))).Notices);
    }

    [Fact]
    public void A_search_from_outside_bengaluru_still_runs_and_says_so()
    {
        // LOC-01.6: Mysuru is outside the launch area.
        var result = ResultOf(Answer(Scope(origin: new SearchPoint(12.2958, 76.6394))));

        Assert.Equal([SearchResults.OutsideCoverageNotice], result.Notices);
    }

    [Fact]
    public void Third_party_results_are_disabled_with_the_flag_off_and_unavailable_with_it_on()
    {
        // OD-04: no licensed third-party adapter exists yet.
        Assert.Equal(new SearchMeta("DISABLED", []), ResultOf(Answer(Scope())).Meta);

        var flagged = new SearchResults(Options(), new TestFlags(Flags.ThirdPartyPlaces));
        var result = flagged.ResultOf(Answer(Scope()), TestVocabulary.Prepared, Now);

        Assert.Equal("UNAVAILABLE", result.Meta.ThirdPartyStatus);
        Assert.Contains(SearchResults.ThirdPartyUnavailableNotice, result.Notices);
    }

    [Fact]
    public void The_summary_shows_the_place_applied_from_the_query_and_the_category_with_rounded_confidences()
    {
        // SRCH-03.1, SRCH-03.3.
        var interpretation = TestVocabulary.Interpret("plumber in whitefield");
        var scope = Scope(origin: new SearchPoint(12.9698, 77.75), originSource: OriginSource.QueryText);

        var summary = ResultOf(Answer(scope, interpretation)).Query;

        Assert.Equal(("plumber in whitefield", "SERVICE", false), (summary.Raw, summary.Intent, summary.Uncertain));
        Assert.Equal(new InterpretedPlace(TestVocabulary.Whitefield, "Whitefield", "QUERY_TEXT", 1),
            summary.InterpretedLocation);
        Assert.Equal(new InterpretedCategoryName(TestVocabulary.Plumbing, "Plumbing", 1),
            summary.InterpretedCategory);
        Assert.Null(summary.DidYouMean);
        Assert.Equal("QUERY_TEXT", ResultOf(Answer(scope, interpretation)).Location.OriginSource);
    }

    [Fact]
    public void Names_follow_the_request_language()
    {
        var interpretation = TestVocabulary.Interpret("plumber in whitefield");
        var answer = Answer(Scope(originSource: OriginSource.Manual), interpretation) with
        {
            Query = new SearchQuery { Q = "plumber in whitefield", Lang = "kn" }
        };

        var result = ResultOf(answer);

        Assert.Equal("ಕೊಳಾಯಿ", result.Query.InterpretedCategory!.Name);
        Assert.Equal("ವೈಟ್‌ಫೀಲ್ಡ್", result.Query.InterpretedLocation!.Name);
        Assert.Equal("MANUAL", result.Location.OriginSource);
    }

    [Fact]
    public void A_brand_is_shown_with_its_confidence()
    {
        var summary = ResultOf(Answer(Scope(), TestVocabulary.Interpret("havels fan"))).Query;

        Assert.Equal(new InterpretedBrandName("Havells", 1), summary.InterpretedBrand);
        Assert.Null(summary.InterpretedLocation);
    }

    [Fact]
    public void A_weak_place_is_offered_as_did_you_mean_before_a_weak_category()
    {
        // SRCH-03.2: below 0.7 nothing is applied; the summary offers it.
        var interpretation = TestVocabulary.Interpret("plumber") with
        {
            LocationSuggestion = new InterpretedLocation(TestVocabulary.Whitefield, "Whitefield", null, 12.97, 77.75,
                "whitfeld", 0.6249),
            CategorySuggestion = new InterpretedCategory(TestVocabulary.AcRepair, "SERVICE", "ac", 0.5)
        };

        var summary = ResultOf(Answer(Scope(), interpretation)).Query;

        Assert.Equal(new DidYouMean("LOCATION", TestVocabulary.Whitefield, "Whitefield", 0.62), summary.DidYouMean);
        Assert.True(summary.Uncertain);
    }

    [Fact]
    public void A_weak_category_is_offered_when_no_place_is()
    {
        var interpretation = TestVocabulary.Interpret("fan") with
        {
            CategorySuggestion = new InterpretedCategory(TestVocabulary.AcRepair, "SERVICE", "ac", 0.456)
        };

        var summary = ResultOf(Answer(Scope(), interpretation)).Query;

        Assert.Equal(new DidYouMean("CATEGORY", TestVocabulary.AcRepair, "AC repair", 0.46), summary.DidYouMean);
    }

    [Theory]
    [InlineData(true, "HOME")]
    [InlineData(false, "ITEM")]
    public void A_rental_says_whether_a_home_was_asked_for(bool isHome, string rental) // RENT-09, ST-113
    {
        var interpretation = TestVocabulary.Interpret("plumber");

        Assert.Null(ResultOf(Answer(Scope(), interpretation)).Query.Rental);
        Assert.Equal(rental, ResultOf(Answer(Scope(), interpretation with { Rental = new RentalQuery(isHome) }))
            .Query.Rental);
    }

    [Fact]
    public void A_category_browse_summarises_as_the_browsed_category()
    {
        var query = new SearchQuery { Filters = new SearchFilters { CategoryId = TestVocabulary.Fans } };

        var summary = ResultOf(Answer(Scope()) with { Query = query, Interpretation = null }).Query;

        Assert.Equal(new QuerySummary("", "", null, "CATEGORY_BROWSE", 1, null,
            new InterpretedCategoryName(TestVocabulary.Fans, "Fans", 1), null, null, false), summary);
    }

    [Fact]
    public void The_page_carries_its_cards_and_next_cursor()
    {
        var ranked = new SearchRanker(Options()).Rank([Offer(), Branch(matchesTitle: true)], Context());

        var result = ResultOf(Answer(Scope()) with
        {
            Results = ranked,
            Branches = ranked.ToDictionary(result => result.Candidate.BranchId,
                result => TestBranchCards.CardOf(result.Candidate.BranchId)),
            NextCursor = "next"
        });

        Assert.Equal(["EXACT_OFFER", "PROVIDER"], result.Results.Select(card => card.ResultKind));
        Assert.Equal("next", result.NextCursor);
    }

    private SearchResult ResultOf(SearchAnswer answer) => results.ResultOf(answer, TestVocabulary.Prepared, Now);

    private (int?, bool, string) LocationOf(SearchScope scope)
    {
        var location = ResultOf(Answer(scope)).Location;
        return (location.RadiusExpandedFromKm, location.AutoExpanded, location.RadiusMode);
    }

    private static SearchScope Scope(int radiusKm = 5, bool isManual = false, SearchPoint? origin = null,
        OriginSource originSource = OriginSource.Device) =>
        new(origin ?? Origin, originSource, radiusKm, isManual);

    private static SearchAnswer Answer(SearchScope scope, QueryInterpretation? interpretation = null) =>
        new(new SearchQuery { Q = interpretation?.Raw ?? "fan" }, interpretation ?? TestVocabulary.Interpret("fan"),
            scope, [], new Dictionary<Guid, BranchCard>(), null);
}
