using System.Data.Common;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// Typeahead (SRCH-01.2, SRCH-02.1, API-20.2, DEC-020; ST-033): the minimum length, names in the answer's language,
/// the user's recent searches first, completed places, the cap, and "Did you mean". Recents left out are counted in
/// <c>search_best_effort_skipped_total{work="recents"}</c> (ST-082).
/// </summary>
public sealed class SearchSuggesterTests : IDisposable
{
    private static readonly Guid User = Guid.Parse("00000000-0000-0000-0000-00000000c001");

    private readonly FakeHistory history = new();
    private readonly MessageLogger<RecentSearchSuggestions> logger = new();
    private readonly ConsentedCallers callers = new();
    private readonly MetricCapture metrics = new();
    private readonly SearchQueryOptions queryOptions = new();

    public void Dispose()
    {
        callers.Dispose();
        metrics.Dispose();
    }

    private double RecentsSkipped() =>
        metrics.Sum(SearchMetrics.BestEffortSkipped, (SearchMetrics.WorkTag, BestEffortWork.Recents));

    [Theory]
    [InlineData("")]
    [InlineData("p")]
    [InlineData("!!")]
    public async Task Nothing_is_suggested_before_two_characters(string text)
    {
        // SRCH-01.2: at least 2 characters; the vocabulary isn't even read.
        Assert.Same(SuggestionsResponse.None, await SuggestAsync(text, userId: User));
        Assert.Equal(0, history.ReadCount);
    }

    [Fact]
    public async Task One_Kannada_grapheme_cluster_is_enough()
    {
        // SRCH-01.2: "ಕೊ" is one grapheme cluster (a consonant and its vowel sign).
        var response = await SuggestAsync("ಕೊ");

        Assert.Contains(new Suggestion("ಕೊಳಾಯಿ", SuggestionKinds.Category, Plumbing, "kn"), response.Suggestions);
    }

    [Fact]
    public async Task Names_are_in_the_answers_language_or_in_Kannada_when_Kannada_is_typed()
    {
        // SRCH-02.1: the query's language is independent of the UI's; Kannada typed reads best as Kannada names.
        Assert.Equal(new Suggestion("Plumbing", SuggestionKinds.Category, Plumbing, "en"),
            Assert.Single((await SuggestAsync("plum")).Suggestions));
        Assert.Equal(new Suggestion("ಕೊಳಾಯಿ", SuggestionKinds.Category, Plumbing, "kn"),
            Assert.Single((await SuggestAsync("plum", lang: "kn")).Suggestions));
        Assert.Equal(new Suggestion("ಕೊಳಾಯಿ", SuggestionKinds.Category, Plumbing, "kn"),
            Assert.Single((await SuggestAsync("ನಲ್ಲಿ")).Suggestions));
        // A brand has no Kannada name yet.
        Assert.Equal(new Suggestion("Havells", SuggestionKinds.Brand, null, "en"),
            Assert.Single((await SuggestAsync("havel", lang: "kn")).Suggestions));
    }

    [Fact]
    public async Task Transliterated_and_mixed_text_complete_too()
    {
        // SRCH-02.1: "nalli repair" (Kannada in Latin letters) and a mixed query.
        Assert.Equal(Plumbing, Assert.Single((await SuggestAsync("nalli rep")).Suggestions).Id);
        Assert.Equal(Plumbing, Assert.Single((await SuggestAsync("ನಲ್ಲಿ rep")).Suggestions).Id);
    }

    [Fact]
    public async Task A_signed_in_users_matching_recent_searches_come_first_newest_first()
    {
        // DEC-020: at most MaxRecent; a recent search matches by its start or a later word's start.
        history.Recent =
        [
            Recent("Plumber in HSR"), Recent("tap leaking"), Recent("best plumbers"), Recent("plumbing tools"),
            Recent("plumber Koramangala"), Recent("ac repair")
        ];

        var response = await SuggestAsync("plum", userId: User);

        Assert.Equal(["Plumber in HSR", "best plumbers", "plumbing tools", "Plumbing"],
            response.Suggestions.Select(suggestion => suggestion.Text));
        Assert.Equal([SuggestionKinds.Recent, SuggestionKinds.Recent, SuggestionKinds.Recent,
            SuggestionKinds.Category], response.Suggestions.Select(suggestion => suggestion.Kind));
        Assert.Equal(history.Recent[0].Id, response.Suggestions[0].Id);
        Assert.Equal(User, history.ReadFor);
    }

    [Fact]
    public async Task A_recent_search_and_a_name_with_the_same_text_are_one_suggestion()
    {
        history.Recent = [Recent("plumbing")];

        var response = await SuggestAsync("plum", userId: User);

        Assert.Equal(new Suggestion("plumbing", SuggestionKinds.Recent, history.Recent[0].Id, "en"),
            Assert.Single(response.Suggestions));
    }

    [Fact]
    public async Task A_guest_gets_no_recent_searches_from_the_server()
    {
        // DEC-020: a guest's recents stay on the device.
        await SuggestAsync("plum");

        Assert.Equal(0, history.ReadCount);
    }

    [Fact]
    public async Task Failing_recent_searches_are_logged_and_the_vocabulary_still_answers()
    {
        // SCR-MC-04: a failing suggestion source is hidden, not shown as an error.
        history.Failure = new NpgsqlException("connection refused");

        var response = await SuggestAsync("plum", userId: User);

        Assert.Equal(Plumbing, Assert.Single(response.Suggestions).Id);
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "Reading recent searches failed; suggestions answer without them", HasException: true)], logger.Entries);
        Assert.Equal(1, RecentsSkipped());
    }

    [Fact]
    public async Task Recent_searches_slower_than_the_timeout_are_left_out()
    {
        // NFR-13: suggestions p95 ≤ 150 ms; a slow history read must not hold the keystroke's answer.
        history.IsHanging = true;

        var response = await SuggestAsync("plum", userId: User,
            configure: options => options.Suggestions.RecentsTimeoutMs = 1);

        Assert.Equal(Plumbing, Assert.Single(response.Suggestions).Id);
        // Expected under load: no stack trace on the hot path.
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "Reading recent searches timed out; suggestions answer without them", HasException: false)],
            logger.Entries);
        Assert.Equal(1, RecentsSkipped());
    }

    [Fact]
    public async Task A_cancelled_request_stops_instead_of_answering_without_recent_searches()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        history.Failure = new OperationCanceledException(cancelled.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            SuggestAsync("plum", userId: User, ct: cancelled.Token));
        Assert.Empty(logger.Messages);
        Assert.Equal(0, RecentsSkipped());
    }

    [Fact]
    public async Task At_most_MaxItems_are_suggested_one_per_text()
    {
        // "ch" completes to many names (Chickpet, and by sound "ceiling fan", "crompton"); the two places named
        // Kannalli are one suggestion.
        var capped = await SuggestAsync("ch", configure: options => options.Suggestions.MaxItems = 2);
        var uncapped = await SuggestAsync("ch");
        var kannalli = await SuggestAsync("kannalli");

        Assert.Equal(2, capped.Suggestions.Count);
        Assert.True(uncapped.Suggestions.Count > 2);
        Assert.Equal(new Suggestion("Kannalli", SuggestionKinds.Locality, KannalliNorth, "en"),
            Assert.Single(kannalli.Suggestions));
    }

    [Theory]
    [InlineData("plumber in kora", "plumber in Koramangala", "en")]
    [InlineData("Plumber  near  kora", "Plumber near Koramangala", "en")]
    [InlineData("plumber in ಕೋರ", "plumber in ಕೋರಮಂಗಲ", "kn")]
    [InlineData("in hsr lay", "in HSR Layout", "en")]
    public async Task After_a_place_marker_the_place_typed_so_far_completes(string text, string completed,
        string locale)
    {
        // SRCH-03.1: the words up to the marker stay as typed; the place completes to a locality.
        var response = await SuggestAsync(text);

        Assert.Contains(response.Suggestions, suggestion => suggestion.Text == completed
            && suggestion.Kind == SuggestionKinds.Locality && suggestion.Locale == locale);
    }

    [Theory]
    [InlineData("plumber in k")]
    [InlineData("plumber near me")]
    [InlineData("near a b c d kora")]
    [InlineData("plumber kora")]
    [InlineData("ac repair in ac")]
    [InlineData("plumber in")]
    public async Task No_place_is_completed_without_a_marker_a_long_enough_place_or_a_locality(string text)
    {
        // "near me" is a filler; a marker more than 4 words back is not this place's; "ac" is a category.
        var response = await SuggestAsync(text);

        Assert.DoesNotContain(response.Suggestions, suggestion => suggestion.Kind == SuggestionKinds.Locality);
    }

    [Theory]
    [InlineData("koramangla", "Koramangala", SuggestionKinds.Locality, "en")]
    [InlineData("cromptn", "crompton", SuggestionKinds.Brand, "en")]
    [InlineData("plumbr", "Plumbing", SuggestionKinds.Category, "en")]
    [InlineData("koramangla", "ಕೋರಮಂಗಲ", SuggestionKinds.Locality, "kn")]
    public async Task When_nothing_completes_the_text_the_name_it_most_resembles_is_offered(string text,
        string meant, string kind, string lang)
    {
        // SRCH-02 spelling suggestions (01 §3.2 step 7).
        var response = await SuggestAsync(text, lang: lang);

        Assert.Empty(response.Suggestions);
        Assert.Equal((meant, kind), (response.DidYouMean?.Text, response.DidYouMean?.Kind));
    }

    [Fact]
    public async Task Equally_close_names_offer_the_first_in_suggestion_order()
    {
        // "kanalle" is as close to both places named Kannalli; the id keeps the answer stable.
        var response = await SuggestAsync("kanalle");

        Assert.Equal(KannalliNorth, response.DidYouMean?.Id);
    }

    [Theory]
    [InlineData("kora")]
    [InlineData("xqzv")]
    public async Task There_is_no_did_you_mean_when_something_completes_or_nothing_is_close(string text)
    {
        Assert.Null((await SuggestAsync(text)).DidYouMean);
    }

    [Fact]
    public async Task With_a_rental_word_no_name_is_guessed_at() // ST-113: "house on rent" isn't "housekeeping"
    {
        Assert.Equal(Plumbing, (await SuggestAsync("tap repar")).DidYouMean?.Id); // resembles "tap repair"
        Assert.Null((await SuggestAsync("tap repar rent")).DidYouMean); // so does this, by its letters
    }

    [Theory] // ST-119, DEC-104 item 4: the box says where the search will start, in the page's language
    [InlineData("plumber in whitefield", "en", "Whitefield", "en")]
    [InlineData("plumber in whitefield", "kn", "ವೈಟ್\u200Cಫೀಲ್ಡ್", "kn")]
    [InlineData("ವೈಟ್ಫೀಲ್ಡ್ ನಲ್ಲಿ ರಿಪೇರಿ", "en", "Whitefield", "en")]
    public async Task The_place_a_search_of_the_text_would_start_from_is_named_beside_the_suggestions(string text,
        string lang, string expected, string expectedLocale)
    {
        var response = await SuggestAsync(text, lang);

        Assert.Equal(new Suggestion(expected, SuggestionKinds.Locality, Whitefield, expectedLocale), response.Place);
    }

    [Theory]
    [InlineData("plumber")]
    [InlineData("havells koramangla 12")] // resembles Koramangala: a search offers the place, and starts elsewhere
    public async Task A_text_that_names_no_place_surely_enough_has_none(string text) =>
        Assert.Null((await SuggestAsync(text)).Place);

    [Fact]
    public void Each_suggestions_locale_follows_its_text()
    {
        Assert.Equal("kn", Suggestion.Of("AC ರಿಪೇರಿ", SuggestionKinds.Recent, null).Locale);
        Assert.Equal("en", Suggestion.Of("AC repair", SuggestionKinds.Recent, null).Locale);
    }

    [Fact]
    public async Task Only_a_caller_who_meets_the_default_policy_gets_their_recent_searches()
    {
        // DEC-006: the endpoint is open to guests, so a signed-in caller without the consents is answered as one.
        Assert.Equal(User, await Suggester().RecentSearchesUserOfAsync(
            callers.Request(ConsentedCallers.Consented(User))));
        Assert.Null(await Suggester().RecentSearchesUserOfAsync(
            callers.Request(ConsentedCallers.WithoutConsents(User))));
        Assert.Null(await Suggester().RecentSearchesUserOfAsync(callers.Request(ConsentedCallers.Guest)));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_consent_check_that_fails_is_logged_and_the_answer_has_no_recent_searches()
    {
        // SCR-MC-04 hides suggestions that fail, so the vocabulary's suggestions answer alone.
        callers.Check.Failure = new NpgsqlException("connection refused");

        Assert.Null(await Suggester().RecentSearchesUserOfAsync(callers.Request(ConsentedCallers.Consented(User))));
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "Checking the caller's consents failed; suggestions answer without recents", HasException: true)],
            logger.Entries);
        Assert.Equal(1, RecentsSkipped());
    }

    [Fact]
    public async Task A_consent_check_slower_than_the_timeout_answers_as_for_a_guest()
    {
        // NFR-13: the check is two database reads; a slow one must not hold the keystroke's answer.
        callers.Check.IsHanging = true;

        Assert.Null(await Suggester(options => options.Suggestions.RecentsTimeoutMs = 1)
            .RecentSearchesUserOfAsync(callers.Request(ConsentedCallers.Consented(User))));
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "Checking the caller's consents timed out; suggestions answer without recents", HasException: false)],
            logger.Entries);
        Assert.Equal(1, RecentsSkipped());
    }

    [Theory]
    [InlineData("p", false)]
    [InlineData(" p ", false)]
    [InlineData("pl", true)]
    [InlineData("ನ", true)]
    public void Only_text_long_enough_to_suggest_is_worth_checking_the_caller_for(string text, bool expected)
    {
        // SRCH-01.2: a shorter keystroke is answered with nothing, so it skips the caller's policy check.
        Assert.Equal(expected, Suggester().IsLongEnoughToSuggest(text));
    }

    [Fact]
    public async Task A_cancelled_request_stops_the_consent_check()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        callers.Check.IsHanging = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Suggester().RecentSearchesUserOfAsync(
            callers.Request(ConsentedCallers.Consented(User), cancelled.Token)));
        Assert.Empty(logger.Messages);
    }

    private Task<SuggestionsResponse> SuggestAsync(string text, string lang = "en", Guid? userId = null,
        Action<SearchOptions>? configure = null, CancellationToken ct = default) =>
        Suggester(configure).SuggestAsync(new SuggestionRequest(text, lang, userId), ct);

    private SearchSuggester Suggester(Action<SearchOptions>? configure = null)
    {
        var options = SearchTestKit.Options(configure);
        var searchMetrics = new SearchMetrics(metrics.Factory);
        return new SearchSuggester(
            new QueryVocabularyCache(new FixedVocabularySource(), NullLogger<QueryVocabularyCache>.Instance),
            new RecentSearchSuggestions(history, options, searchMetrics, logger),
            new QueryReader(queryOptions, searchMetrics, NullLogger<QueryReader>.Instance), options);
    }

    private static RecentSearch Recent(string text) =>
        new(Guid.CreateVersion7(), text, "en", null, new Dictionary<string, string>(), SearchTestKit.Now);

    private sealed class FixedVocabularySource : ISearchVocabularySource
    {
        public Task<SearchVocabulary> GetAsync(CancellationToken ct) => Task.FromResult(Source);
    }

    private sealed class FakeHistory : ISearchHistory
    {
        public List<RecentSearch> Recent { get; set; } = [];

        public Exception? Failure { get; set; }

        /// <summary>Answers only when cancelled, like a stalled database read.</summary>
        public bool IsHanging { get; set; }

        public int ReadCount { get; private set; }

        public Guid? ReadFor { get; private set; }

        public async Task<IReadOnlyList<RecentSearch>> RecentAsync(Guid userId, CancellationToken ct)
        {
            ReadCount++;
            ReadFor = userId;
            if (IsHanging) await EndlessWork.UntilCancelledAsync(ct);
            return await (Failure is null
                ? Task.FromResult<IReadOnlyList<RecentSearch>>(Recent)
                : Task.FromException<IReadOnlyList<RecentSearch>>(Failure));
        }

        public Task RememberAsync(SearchToRemember search, DbConnection connection, CancellationToken ct) =>
            throw new InvalidOperationException("Suggestions never record a search.");
    }
}
