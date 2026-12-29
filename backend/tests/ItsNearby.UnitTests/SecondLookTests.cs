using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Logging;
using static ItsNearby.UnitTests.SearchTestKit;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-009, BUG-007 (DEC-110; design Docs/design/BUG-007-second-look.md §3): what a search that found nothing looks for
/// instead, at most two tries, over the same connection and within the same time.
/// </summary>
public sealed class SecondLookTests : IDisposable
{
    private readonly FakeDocumentStore store = new() { Options = PatientOptions() };
    private readonly MessageLogger<CandidateFinder> logger = new();
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    [Theory]
    [InlineData("plumbar", "plumber: plumber")] // misspelt
    [InlineData("cieling fan", "ceiling fan: ceiling fan")]
    [InlineData("plumbar in whitefield", "plumber in whitefield: plumber")] // its place stays
    [InlineData("plumbar shop", "plumber shop: plumber shop")]
    [InlineData("lakshmi store", "lakshmi store: lakshmi")] // a name without its shop word
    [InlineData("havels fan cheapest", "havels fan: havels fan")] // a word the catalog doesn't know
    [InlineData("fan and saree", "fan saree: fan saree")] // or one that names nothing
    [InlineData("xyzabc and shop", "xyzabc and shop: xyzabc and")] // "shop" alone would list every shop there is
    [InlineData("best fan near me", "fan near me: fan")]
    [InlineData("plumbar urgent", "plumber urgent: plumber urgent", "plumber: plumber")]
    [InlineData("best fan shop", "best fan shop: best fan", "fan shop: fan shop")] // "best" may be in its name
    [InlineData("lakshmi plumbar store", "lakshmi plumber store: lakshmi plumber", "plumber store: plumber store")]
    [InlineData("plumbar nearvy", "plumber nearby: plumber")] // a corrected word is never left out
    [InlineData("xyzabc saree rent", "saree rent: saree rent")] // nor is "rent"
    [InlineData("lakshmi saree store rent", "lakshmi saree store rent: lakshmi saree rent",
        "saree store rent: saree store rent")]
    public void What_may_be_a_name_is_searched_first_and_then_only_the_words_the_catalog_knows(string query,
        params string[] tries)
    {
        var typed = Interpret(query);
        var again = SecondReadingsOf(typed);

        Assert.Equal(tries, again.Select(read => $"{read.SearchedFor!.Text}: {read.SearchedFor.Shown}"));
        Assert.All(again, read => Assert.Equal((typed.Raw, typed.Normalized), (read.Raw, read.Normalized)));
        Assert.All(again, read => Assert.Empty(read.SecondLookTexts));
    }

    [Theory]
    [InlineData("ceiling fan")] // known words, wherever they are sold: nothing found is the truth
    [InlineData("saree fan")]
    [InlineData("xyzabc")] // no known word would be left
    [InlineData("xyzabc cheapest")]
    [InlineData("shop")]
    [InlineData("?!")]
    [InlineData("in whitefield")]
    [InlineData("nearvy")] // corrected to a filler, which leaves nothing to search for
    [InlineData("saree rent")] // no category rents sarees out, and "saree" alone is another search (RENT-10)
    [InlineData("fan near whitfild")] // a place only offered, and its "near", never change
    [InlineData("fan shop near whitfild")] // nor are they part of a shop's name
    public void Other_words_have_no_second_look(string query)
    {
        Assert.Empty(SecondReadingsOf(Interpret(query)));
    }

    [Fact]
    public void A_change_that_names_another_place_is_another_search()
    {
        // The catalog has "koramangala" too, in a category's alias, so the misspelt word is corrected to it.
        var vocabulary = new QueryVocabulary(Source with
        {
            Categories = [.. Source.Categories, new VocabularyCategory(Guid.CreateVersion7(), CategoryKinds.Product,
                "Blouses", null, [new VocabularyAlias("en", "koramangala blouses")], null, DefaultFreshness)]
        });
        var typed = QueryInterpreter.Interpret("kroamagnala fan", vocabulary, new SearchQueryOptions());

        Assert.Equal((null, null), (typed.Location, typed.LocationSuggestion));
        Assert.Equal(["koramangala fan"], typed.SecondLookTexts);
        Assert.Equal(Koramangala, Interpret("koramangala fan").Location?.LocalityId);
        Assert.Empty(Reader().SecondReadingsOf(typed, vocabulary, placeChoice: null));
    }

    [Fact]
    public void A_shop_word_asks_for_shops_in_every_try()
    {
        // BUG-011 would be back if the corrected "grosery store" no longer asked for shops.
        var again = SecondReadingsOf(Interpret("best plumbar shop"));

        Assert.Equal(["best plumber", "plumber"],
            again.Select(read => string.Join(' ', read.Keywords.Select(keyword => keyword.Text))));
        Assert.All(again, read => Assert.True(read.AsksForShop));
    }

    [Fact]
    public void A_second_reading_that_fails_is_the_plain_words()
    {
        var reader = new QueryReader(new SearchQueryOptions(), new SearchMetrics(metrics.Factory),
            new MessageLogger<QueryReader>())
        {
            InterpretAgain = (_, _, _, _) => throw new InvalidOperationException("the parser broke")
        };

        var again = Assert.Single(reader.SecondReadingsOf(Interpret("plumbar"), Prepared, placeChoice: null));

        Assert.Equal(new SearchedWords("plumber", "plumber"), again.SearchedFor);
        Assert.Equal(1, metrics.Sum(SearchMetrics.InterpretationFailures));
    }

    [Fact]
    public async Task The_other_words_are_searched_when_the_typed_ones_find_nothing_over_the_same_connection()
    {
        store.SecondLookDocuments["plumber"] = [Branch(distanceKm: 30)];

        var ring = await FindAsync("plumbar");

        Assert.Equal((50, 1), (ring!.RadiusKm, ring.Candidates.Count));
        Assert.Equal("plumber", ring.SecondLook!.Words!.SearchedFor!.Shown);
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
        Assert.Equal((1, 0, 0), SecondLooks());
    }

    [Theory]
    [InlineData("best plumber", 1)] // found with the whole name, so the known word alone is never searched
    [InlineData("plumber", 2)]
    public async Task The_tries_end_with_the_first_that_finds_something(string foundBy, int lookCount)
    {
        store.SecondLookDocuments[foundBy] = [Branch()];

        var ring = await FindAsync("best plumbar");

        Assert.Equal(foundBy, ring!.SecondLook!.Words!.SearchedFor!.Shown);
        Assert.Equal((lookCount, 1), (store.SecondLookPlans.Count, store.OpenedCount));
        Assert.Equal((1, 0, 0), SecondLooks());
    }

    [Fact]
    public async Task What_the_typed_words_find_is_the_answer()
    {
        store.Documents = [Branch(distanceKm: 30)];
        store.SecondLookDocuments["plumber"] = [Branch(distanceKm: 1)];

        var ring = await FindAsync("plumbar");

        Assert.Equal(30, Assert.Single(ring!.Candidates).DistanceKm);
        Assert.Null(ring.SecondLook);
        Assert.Empty(store.SecondLookPlans);
        Assert.Equal((0, 0, 0), SecondLooks());
    }

    [Fact]
    public async Task Other_words_that_find_nothing_either_leave_the_first_answer()
    {
        var ring = await FindAsync("best plumbar");

        Assert.Empty(ring!.Candidates);
        Assert.Null(ring.SecondLook);
        Assert.Equal(2, store.SecondLookPlans.Count);
        Assert.Equal((0, 1, 0), SecondLooks()); // one search, however many tries
    }

    [Fact]
    public async Task Without_other_words_the_search_ends_with_the_first_look()
    {
        var ring = await FindAsync("ceiling fan");

        Assert.Empty(ring!.Candidates);
        Assert.Empty(store.SecondLookPlans);
        Assert.Equal((0, 0, 0), SecondLooks());
    }

    [Fact]
    public async Task A_second_look_that_runs_out_of_time_answers_that_nothing_was_found()
    {
        // DEC-025 item 2: the two looks share one limit. The first ended in time, so the search isn't refused.
        store.Options = Options(options => (options.ProbeTimeoutMs, options.ReadTimeoutMs) = (1_000, 1_500));
        store.HoldRead = (_, limit) =>
            store.SecondLookPlans.Count == 0 ? Task.CompletedTask : EndlessWork.UntilCancelledAsync(limit);

        var ring = await FindAsync("plumbar");

        Assert.Empty(ring!.Candidates);
        Assert.Equal((0, 0, 1), SecondLooks());
        Assert.Equal(0, metrics.Sum(SearchMetrics.Refused));
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "A search's second look ran out of time; answering that nothing was found", HasException: false)],
            logger.Entries);
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
    }

    [Fact]
    public async Task A_second_look_the_caller_cancels_is_cancelled_not_answered()
    {
        using var callerCancels = new CancellationTokenSource();
        store.HoldRead = async (_, limit) =>
        {
            if (store.SecondLookPlans.Count == 0) return;
            await callerCancels.CancelAsync();
            await EndlessWork.UntilCancelledAsync(limit);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FindAsync("plumbar", callerCancels.Token));

        Assert.Equal((0, 0, 0), SecondLooks());
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
    }

    [Fact]
    public async Task After_a_count_that_ran_out_of_time_there_is_no_second_look()
    {
        // 07 SR-7: a wider ring may hold what was typed, so "nothing found" isn't known to be true.
        store.Options = Options(options => options.ProbeTimeoutMs = 20);
        store.HoldCount = EndlessWork.UntilCancelledAsync;

        var ring = await FindAsync("plumbar");

        Assert.True(ring!.IsProbeFallback);
        Assert.Empty(store.SecondLookPlans);
    }

    [Fact]
    public async Task A_try_whose_count_ran_out_of_time_is_the_last()
    {
        store.Options = Options(options => options.ProbeTimeoutMs = 1_000);
        store.HoldCount = limit =>
            store.SecondLookPlans.Count == 0 ? Task.CompletedTask : EndlessWork.UntilCancelledAsync(limit);
        store.SecondLookDocuments["plumber"] = [Branch()];

        var ring = await FindAsync("best plumbar");

        Assert.Empty(ring!.Candidates);
        Assert.Single(store.SecondLookPlans);
        Assert.Equal((0, 1, 0), SecondLooks());
    }

    private (double Hits, double Misses, double Late) SecondLooks() =>
        (CountOf(SearchMetrics.Hit), CountOf(SearchMetrics.Miss), CountOf(SearchMetrics.Late));

    private double CountOf(string outcome) =>
        metrics.Sum(SearchMetrics.SecondLooks, (SearchMetrics.OutcomeTag, outcome));

    private QueryReader Reader() =>
        new(new SearchQueryOptions(), new SearchMetrics(metrics.Factory), new MessageLogger<QueryReader>());

    private List<QueryInterpretation> SecondReadingsOf(QueryInterpretation typed) =>
        [.. Reader().SecondReadingsOf(typed, Prepared, placeChoice: null)];

    private Task<SearchRing?> FindAsync(string query, CancellationToken ct = default)
    {
        var typed = Interpret(query);
        SearchPlan PlanOf(QueryInterpretation words) =>
            SearchPlanner.PlanOf(words, new SearchQuery { Q = query }, Origin, Prepared, Now);
        var secondLooks = Reader().SecondReadingsOf(typed, Prepared, placeChoice: null)
            .Select(words => new SearchLook(words, PlanOf(words)));
        return new CandidateFinder(store, store.Options, new SearchMetrics(metrics.Factory), logger)
            .FindAsync(PlanOf(typed), fixedRadiusKm: null, secondLooks, ct);
    }
}
