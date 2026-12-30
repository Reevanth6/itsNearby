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

    [Theory] // BUG-084
    [InlineData("toor dal urgent", "toor dal urgent")]
    [InlineData("toor dal 2 kg", "toor dal")] // too short, or a number, to name a thing
    [InlineData("toor and dal", "toor dal")]
    [InlineData("toor dal shop", "toor dal")] // the shop word always stays
    [InlineData("toor dal in whitefield", "toor dal")]
    [InlineData("toor toor dal", "toor dal")]
    public void The_listings_are_asked_about_the_words_of_a_query_the_catalog_knows_none_of(string query, string asked)
    {
        Assert.Equal(asked, string.Join(' ', Interpret(query).ListedWordsQuestion!.AskedWords));
    }

    [Theory]
    [InlineData("fan zubaida")] // the catalog knows what is wanted
    [InlineData("plumbar zubaida")] // and what is meant
    [InlineData("toor")] // nothing would be left
    [InlineData("toor store")]
    [InlineData("toor near whitfild")] // an offered place's words aren't the thing's
    [InlineData("and 25")]
    [InlineData("?!")]
    public void Of_any_other_query_they_are_not_asked(string query)
    {
        Assert.Null(Interpret(query).ListedWordsQuestion);
    }

    [Fact]
    public void They_are_asked_about_eight_words_at_the_most()
    {
        const string eight = "zubaida mandira kolluru gangotri xyzabc pqrstuv wvutsrq lmnopqr";

        Assert.Equal(eight, string.Join(' ', Interpret(eight).ListedWordsQuestion!.AskedWords));
        Assert.Null(Interpret(eight + " hijklmn").ListedWordsQuestion);
        Assert.Equal(8, Interpret(eight + " 25").ListedWordsQuestion!.AskedWords.Count); // only those asked about count
    }

    [Theory]
    [InlineData("toor dal urgent", "toor dal", "toor dal")]
    [InlineData("urgent toor dal in whitefield", "toor dal", "toor dal in whitefield")] // its place stays
    [InlineData("toor and dal 2 kg shop", "toor dal", "toor dal shop")] // and its shop word
    [InlineData("toor dal urgent", "", null)] // nothing left to search for
    [InlineData("toor dal", "toor dal", null)] // sold, but not here: nothing found is the truth
    public void The_words_no_listing_has_are_left_out(string query, string listed, string? text)
    {
        Assert.Equal(text, Interpret(query).ListedWordsQuestion!.TextWith(listed.Split(' ').ToHashSet()));
    }

    [Fact]
    public async Task The_listings_words_are_searched_last_over_the_same_connection()
    {
        store.OfferedWords.Add("toor");
        store.SecondLookDocuments["toor"] = [Offer(distanceKm: 30)];

        var ring = await FindAsync("toor urgent store");

        Assert.Equal((50, "toor store"), (ring!.RadiusKm, ring.SecondLook!.Words!.SearchedFor!.Text));
        Assert.Equal(["toor urgent", "toor"],
            store.SecondLookPlans.Select(plan => string.Join(' ', plan.TypedKeywords)));
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
        Assert.Equal((1, 0, 0), SecondLooks());
    }

    [Theory]
    [InlineData("toor urgent store", "toor urgent", 0)] // found before they are asked
    [InlineData("toor urgent", "", 1)] // asked, and no listing has a word of it
    public async Task The_listings_are_asked_only_when_needed_and_their_no_ends_the_search(string query, string foundBy,
        int questionCount)
    {
        store.SecondLookDocuments[foundBy] = [Branch()];

        var ring = await FindAsync(query);

        Assert.Equal(questionCount == 0, ring!.Candidates.Count > 0);
        Assert.Equal(questionCount, store.AskedWords.Count);
        Assert.Equal((1 - questionCount, 0, 0), SecondLooks()); // no look was made, so none is counted
    }

    [Theory]
    [InlineData(null, 50)]
    [InlineData(5, 5)]
    public async Task The_listings_are_asked_as_far_as_the_search_may_look(int? fixedRadiusKm, int askedKm)
    {
        await FindAsync("toor urgent", fixedRadiusKm: fixedRadiusKm);

        Assert.Equal([askedKm], store.AskedRadiiKm);
    }

    [Fact]
    public async Task A_question_that_runs_out_of_time_answers_that_nothing_was_found()
    {
        store.Options = Options(options => (options.ProbeTimeoutMs, options.ReadTimeoutMs) = (1_000, 1_500));
        store.HoldQuestion = EndlessWork.UntilCancelledAsync;

        var ring = await FindAsync("toor urgent");

        Assert.Empty(ring!.Candidates);
        Assert.Equal((0, 0, 1), SecondLooks());
        Assert.Equal(0, metrics.Sum(SearchMetrics.Refused));
        Assert.Equal((1, 1), (store.OpenedCount, store.DisposedCount));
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

    private Task<SearchRing?> FindAsync(string query, CancellationToken ct = default, int? fixedRadiusKm = null)
    {
        var typed = Interpret(query);
        SearchPlan PlanOf(QueryInterpretation words) =>
            SearchPlanner.PlanOf(words, new SearchQuery { Q = query }, Origin, Prepared, Now);
        SearchLook LookFor(QueryInterpretation words) => new(words, PlanOf(words));
        var secondLooks = new SecondLooks(Reader().SecondReadingsOf(typed, Prepared, placeChoice: null).Select(LookFor))
        {
            OfListedWords = typed.ListedWordsQuestion is not { } question
                ? null
                : new ListedWordsLook(question.AskedWords, listed => question.TextWith(listed) is { } text
                    && Reader().SecondReadingOf(typed, text, Prepared, placeChoice: null) is { } again
                        ? LookFor(again)
                        : null)
        };
        return new CandidateFinder(store, store.Options, new SearchMetrics(metrics.Factory), logger)
            .FindAsync(PlanOf(typed), fixedRadiusKm, secondLooks, ct);
    }
}
