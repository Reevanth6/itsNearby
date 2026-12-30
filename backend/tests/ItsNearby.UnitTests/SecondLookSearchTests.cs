using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-009, BUG-007, BUG-011 (DEC-110): the whole search, when the typed words find nothing and when shops are asked
/// for: what it answers, what it says it searched for, and its later pages.
/// </summary>
public sealed class SecondLookSearchTests
{
    private readonly FakeDocumentStore store = new();
    private SearchVocabulary vocabulary = TestVocabulary.Source;

    [Fact]
    public async Task A_misspelt_word_is_answered_with_what_it_misspells_and_the_answer_says_so()
    {
        store.SecondLookDocuments["plumber"] = [Branch()];

        var page = await PageAsync(Near("plumbar"));

        Assert.Single(page.Results);
        Assert.Equal(("plumbar", "plumbar", "plumber"),
            (page.Query.Raw, page.Query.Normalized, page.Query.SearchedFor));
        Assert.Equal((TestVocabulary.Plumbing, "SERVICE"),
            (page.Query.InterpretedCategory!.Id, page.Query.Intent));
    }

    [Fact]
    public async Task What_the_typed_words_find_names_no_other_words()
    {
        store.Documents = [Branch()];

        Assert.Null((await PageAsync(Near("plumbar"))).Query.SearchedFor);
    }

    [Fact]
    public async Task When_the_other_words_find_nothing_either_the_answer_is_of_the_typed_ones()
    {
        var page = await PageAsync(Near("plumbar"));

        Assert.Empty(page.Results);
        Assert.Equal((null, "plumbar"), (page.Query.SearchedFor, page.Query.Normalized));
        Assert.Single(store.SecondLookPlans);
    }

    [Fact]
    public async Task The_place_the_radius_and_the_filters_of_the_search_hold_for_the_second_look()
    {
        store.SecondLookDocuments["plumber"] = [Branch(distanceKm: 4)];

        var page = await PageAsync(Near("plumbar in whitefield") with
        {
            RadiusKm = 7,
            Filters = new SearchFilters { VerifiedOnly = true }
        });

        var plan = Assert.Single(store.SecondLookPlans);
        Assert.Equal((12.9698, 77.75, true), (plan.OriginLat, plan.OriginLon, plan.Filters.VerifiedOnly));
        Assert.Equal([7, 7], store.ReadRadiiKm);
        Assert.Equal((7, "QUERY_TEXT", "plumber"),
            (page.Location.RadiusKm, page.Location.OriginSource, page.Query.SearchedFor));
    }

    [Fact]
    public async Task Later_pages_are_of_the_words_the_first_one_searched_for()
    {
        store.SecondLookDocuments["plumber"] = [.. Enumerable.Range(1, 3).Select(km => Branch(distanceKm: km))];
        var search = Near("plumbar") with { Limit = 2 };
        var first = await PageAsync(search);

        // A document with the misspelt word itself, indexed in between, isn't on the list.
        store.Documents = store.SecondLookDocuments["plumber"];
        store.SecondLookDocuments.Clear();
        var second = await PageAsync(search with { Cursor = first.NextCursor });

        Assert.Equal((2, 1), (first.Results.Count, second.Results.Count));
        Assert.Equal(["plumber"], store.LastPlan!.TypedKeywords);
        Assert.Equal(("plumbar", "plumber"), (second.Query.Normalized, second.Query.SearchedFor));
        Assert.Null(second.NextCursor);
        Assert.Single(store.SecondLookPlans);
    }

    [Fact]
    public async Task A_later_page_that_holds_nothing_any_more_is_not_looked_for_again()
    {
        store.Documents = [.. Enumerable.Range(1, 3).Select(km => Branch(distanceKm: km))];
        var search = Near("plumbar") with { Limit = 2 };
        var first = await PageAsync(search);

        store.Documents = [];
        store.SecondLookDocuments["plumber"] = [Branch()];
        var second = await PageAsync(search with { Cursor = first.NextCursor });

        Assert.Empty(second.Results);
        Assert.Empty(store.SecondLookPlans);
    }

    [Fact]
    public async Task Words_only_the_listings_know_are_searched_and_paged_without_the_others() // BUG-084
    {
        store.OfferedWords.UnionWith(["toor", "dal"]);
        store.SecondLookDocuments["toor dal"] = [.. Enumerable.Range(1, 3).Select(km => Offer(distanceKm: km))];
        var search = Near("toor dal urgent") with { Limit = 2 };

        var first = await PageAsync(search);
        store.Documents = store.SecondLookDocuments["toor dal"];
        var second = await PageAsync(search with { Cursor = first.NextCursor });

        Assert.Equal((2, 1), (first.Results.Count, second.Results.Count));
        Assert.Equal(("toor dal urgent", "toor dal"), (first.Query.Normalized, first.Query.SearchedFor));
        Assert.Equal("toor dal", second.Query.SearchedFor);
        Assert.Equal(["toor dal urgent"], store.AskedWords); // the second page asks nothing
    }

    [Fact]
    public async Task Words_that_are_sold_but_not_here_have_nothing_else_to_search_for()
    {
        store.OfferedWords.UnionWith(["toor", "dal"]);

        var page = await PageAsync(Near("toor dal"));

        Assert.Empty(page.Results);
        Assert.Null(page.Query.SearchedFor);
        Assert.Empty(store.SecondLookPlans);
    }

    [Fact]
    public async Task Words_that_name_a_place_once_another_is_left_out_are_another_search()
    {
        const string typed = "zubaida urgentlywanted mandira bestestbargain kolluru";
        vocabulary = vocabulary with
        {
            Localities = [.. vocabulary.Localities, new VocabularyLocality(Guid.CreateVersion7(), "Zubaida Mandira Kolluru", null,
                [], 12.9, 77.6, true, 0)]
        };
        store.OfferedWords.UnionWith(["zubaida", "mandira", "kolluru"]);

        var page = await PageAsync(Near(typed));

        Assert.Equal([typed], store.AskedWords);
        Assert.Null(page.Query.SearchedFor);
        Assert.Empty(store.SecondLookPlans);
    }

    [Fact]
    public async Task A_browse_that_finds_nothing_has_no_words_to_change()
    {
        var page = await PageAsync(Near("") with { Filters = new SearchFilters { CategoryId = TestVocabulary.Fans } });

        Assert.Empty(page.Results);
        Assert.Empty(store.SecondLookPlans);
    }

    [Fact]
    public async Task A_shop_search_lists_the_near_shop_above_the_offers_farther_away() // BUG-011
    {
        var shop = Branch(distanceKm: 0.4, matchScore: 0.6);
        store.Documents = [Offer(distanceKm: 3), Offer(distanceKm: 4), Offer(distanceKm: 4.5), shop];

        var page = await PageAsync(Near("fan shop"));

        Assert.Equal(["PROVIDER", "EXACT_OFFER", "EXACT_OFFER", "EXACT_OFFER"],
            page.Results.Select(card => card.ResultKind));
        Assert.Equal(shop.BranchId, page.Results[0].BranchId);
        Assert.Equal(["fan"], store.LastPlan!.TypedKeywords);
        Assert.Equal(("fan shop", null), (page.Query.Normalized, page.Query.SearchedFor));
        // One shop isn't enough of an answer, so wider rings were looked at.
        Assert.Equal(50, page.Location.RadiusKm);
    }

    [Fact]
    public async Task A_shop_search_is_paged_without_repeating_or_skipping_a_shop()
    {
        store.Documents =
            [.. Enumerable.Range(1, 3).Select(km => Branch(distanceKm: km)), Offer(), Offer(distanceKm: 2)];
        var search = Near("fan shop") with { Limit = 2 };

        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await PageAsync(search with { Cursor = cursor });
            ids.AddRange(page.Results.Select(card => card.BranchId));
            cursor = page.NextCursor;
        } while (cursor is not null);

        Assert.Equal(store.Documents.Select(document => document.BranchId), ids);
    }

    private static SearchQuery Near(string words) => new() { Q = words, Lat = Origin.Lat, Lon = Origin.Lon };

    private async Task<SearchResult> PageAsync(SearchQuery query)
    {
        var options = PatientOptions();
        store.Options = options;
        var metrics = new SearchMetrics(TestMeters.Factory);
        var clock = new SettableClock();
        var log = new QueryInterpretationLog(new BestEffortWriter(new FakeConnections(), options, metrics),
            new UuidV7Generator(), options, NullLogger<QueryInterpretationLog>.Instance)
        { NextSample = () => 1 };
        var collaborators = new SearchCollaborators(options, Tokens(clock, options), new SearchRanker(options),
            new SearchResults(options, new TestFlags()), log, clock, new TestBranchCards(), new TestOfferCardPrices(),
            new TestRentalCards(), new TestSeriousReports());
        var service = new SearchService(
            new QueryVocabularyCache(new FixedVocabularySource(vocabulary), NullLogger<QueryVocabularyCache>.Instance),
            new QueryReader(new SearchQueryOptions(), metrics, NullLogger<QueryReader>.Instance),
            new CandidateFinder(store, options, metrics, NullLogger<CandidateFinder>.Instance), collaborators);
        return (await service.SearchAsync(query, Task.FromResult<Guid?>(null), CancellationToken.None)).Result!;
    }

    private sealed class FixedVocabularySource(SearchVocabulary vocabulary) : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(vocabulary);
    }
}
