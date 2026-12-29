using System.Globalization;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>An item of <c>GET /v1/search/suggestions</c> (API-20.2).</summary>
/// <param name="Text">What the input shows, and sends as <c>q</c> when chosen.</param>
/// <param name="Kind">A <see cref="SuggestionKinds"/> value.</param>
/// <param name="Id">The category or locality; the recent search (its history entry); null for a brand.</param>
/// <param name="Locale">kn when <paramref name="Text"/> has Kannada script (shown in a Kannada font), else en.</param>
public sealed record Suggestion(string Text, string Kind, Guid? Id, string Locale)
{
    public static Suggestion Of(string text, string kind, Guid? id) =>
        new(text, kind, id, text.Any(QueryText.IsKannada) ? QueryVocabulary.Kannada : QueryVocabulary.English);
}

/// <summary>
/// The response of <c>GET /v1/search/suggestions</c> (API-20.2): the suggestions, best first, and when nothing in the
/// vocabulary starts with the text, the name it most resembles (SRCH-02 spelling suggestions, 01 §3.2 step 7).
/// </summary>
public sealed record SuggestionsResponse(IReadOnlyList<Suggestion> Suggestions, Suggestion? DidYouMean)
{
    public static readonly SuggestionsResponse None = new([], null);

    /// <summary>
    /// SRCH-03.1: the locality that a search of the text as typed starts from, named in the answer's language; null
    /// when the text names none surely enough to be applied.
    /// </summary>
    public Suggestion? Place { get; init; }
}

/// <summary>The query string of <c>GET /v1/search/suggestions</c> (API-20.2, SRCH-01.2; DEC-020).</summary>
public sealed class SuggestionParameters
{
    public string? Q { get; set; }
    public string? Lang { get; set; }
}

/// <summary>What is typed (control characters stripped and trimmed), the answer's language, and who asks.</summary>
public sealed record SuggestionRequest(string Text, string Lang, Guid? UserId);

/// <summary>
/// Typeahead (SRCH-01.2, SRCH-02.1, API-20.2, DEC-020): the signed-in user's matching recent searches first (at most
/// <see cref="SearchSuggestionOptions.MaxRecent"/>), then the categories, brands and localities the text completes to
/// in either script (<see cref="SuggestionIndex"/>), then, after a place marker ("plumber in jaya"), the query with
/// the localities the place typed so far completes to; one suggestion per text, at most
/// <see cref="SearchSuggestionOptions.MaxItems"/>. Names are in the answer's language, or in Kannada when Kannada is
/// typed. Nothing is suggested until the text is long enough (SRCH-01.2: 2 characters or 1 Kannada grapheme cluster).
/// Beside them, the place the search would start from, read as the search reads it (<see cref="QueryReader"/>).
/// </summary>
/// <remarks>
/// Stateless, and the index is per taxonomy snapshot, so a taxonomy change shows at the next snapshot (07 §6). Guest
/// answers depend only on the text and the language, so browsers and the CDN cache them (SearchEndpoints).
/// </remarks>
internal sealed class SearchSuggester(
    QueryVocabularyCache vocabularies, RecentSearchSuggestions recents, QueryReader reader, SearchOptions options)
{
    /// <summary>How long browsers and the CDN may keep a guest's answer.</summary>
    public int CacheSeconds => options.Suggestions.CacheSeconds;

    /// <summary>
    /// Whose recent searches the answer may include (<see cref="RecentSearchSuggestions.UserOfAsync"/>).
    /// </summary>
    public Task<Guid?> RecentSearchesUserOfAsync(HttpContext context) => recents.UserOfAsync(context);

    /// <summary>Whether the text gets any suggestion (SRCH-01.2), so shorter text costs no caller check.</summary>
    public bool IsLongEnoughToSuggest(string text) => IsLongEnough(QueryText.Normalize(text));

    public async Task<SuggestionsResponse> SuggestAsync(SuggestionRequest request, CancellationToken ct)
    {
        var normalized = QueryText.Normalize(request.Text);
        if (!IsLongEnough(normalized)) return SuggestionsResponse.None;

        var settings = options.Suggestions;
        var suggestions = new SuggestionList(settings.MaxItems);
        if (request.UserId is { } userId)
            suggestions.AddAll(await recents.FindAsync(userId, normalized, settings.MaxRecent, ct));
        var vocabulary = await vocabularies.GetAsync(ct);
        var nameLang = normalized.Any(QueryText.IsKannada) ? QueryVocabulary.Kannada : request.Lang;
        var completions = vocabulary.Suggestions.Find(normalized)
            .Select(candidate => SuggestionOf(candidate.Target, nameLang))
            .Concat(PlaceCompletionsOf(request.Text, vocabulary, nameLang))
            .ToList();
        suggestions.AddAll(completions);
        var didYouMean = completions.Count == 0 ? DidYouMeanOf(normalized, vocabulary, nameLang) : null;
        return new SuggestionsResponse(suggestions.Items, didYouMean)
        {
            Place = PlaceOf(request, vocabulary)
        };
    }

    /// <summary>In the page's language, whatever is typed: it is the page that names it ("In Whitefield").</summary>
    private Suggestion? PlaceOf(SuggestionRequest request, QueryVocabulary vocabulary) =>
        reader.Read(request.Text, vocabulary).Location is { } place
            ? Suggestion.Of(SearchCards.NameIn(request.Lang, place.NameEn, place.NameKn), SuggestionKinds.Locality,
                place.LocalityId)
            : null;

    private bool IsLongEnough(string normalizedText)
    {
        var settings = options.Suggestions;
        var graphemeCount = new StringInfo(normalizedText).LengthInTextElements;
        return normalizedText.Any(QueryText.IsKannada)
            ? graphemeCount >= settings.MinKannadaGraphemes
            : graphemeCount >= settings.MinCharacters;
    }

    /// <summary>
    /// "plumber in jaya" completes to "plumber in Jayanagar" (SRCH-03.1: a place in the query): the words after the
    /// last place marker, up to <see cref="QueryScan.MaxPhraseWords"/> of them, complete to localities; the words up
    /// to the marker stay as typed. "near me" is a filler (01 §3.2 step 5a), not a place.
    /// </summary>
    private IEnumerable<Suggestion> PlaceCompletionsOf(string text, QueryVocabulary vocabulary, string nameLang)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var firstPossibleMarker = Math.Max(0, words.Length - 1 - QueryScan.MaxPhraseWords);
        for (var markerAt = words.Length - 2; markerAt >= firstPossibleMarker; markerAt--)
        {
            if (!PlaceFinder.IsMarker(QueryText.Normalize(words[markerAt]))) continue;
            var markedPlace = QueryText.Normalize(string.Join(' ', words[markerAt..]));
            var place = QueryText.Normalize(string.Join(' ', words[(markerAt + 1)..]));
            if (vocabulary.Fillers.MatchExactOrSound(markedPlace).Count > 0 || !IsLongEnough(place)) return [];
            var typedBefore = string.Join(' ', words[..(markerAt + 1)]);
            return vocabulary.Suggestions.Find(place)
                .Where(candidate => candidate.Target.Kind == SuggestionKinds.Locality)
                .Select(candidate => Suggestion.Of(
                    $"{typedBefore} {SuggestionOf(candidate.Target, nameLang).Text}", SuggestionKinds.Locality,
                    candidate.Target.Id));
        }
        return [];
    }

    /// <summary>
    /// The category, locality or brand whose name or alias the whole text most resembles (sound keys' trigram
    /// similarity of at least <see cref="SearchQueryOptions.MinSimilarity"/>, as query understanding guesses a
    /// misspelling): "plumbr" → Plumbing, "jaynagar" → Jayanagar.
    /// </summary>
    private Suggestion? DidYouMeanOf(string normalizedText, QueryVocabulary vocabulary, string nameLang)
    {
        // ST-113: "house on rent" resembles "housekeeping", and means nothing of the kind.
        if (RentalFinder.HasRentalWord(QueryScan.Of(normalizedText, vocabulary, reader.Options))) return null;
        var minSimilarity = reader.Options.MinSimilarity;
        const int minKeyLength = QueryScan.MinSimilarKeyLength;
        var categories = vocabulary.Categories.Match(normalizedText, minSimilarity, minKeyLength)
            .Select(match => (Target: SuggestionIndex.TargetOf(match.Payload.Category), match.Similarity));
        var localities = vocabulary.Localities.Match(normalizedText, minSimilarity, minKeyLength)
            .Select(match => (Target: SuggestionIndex.TargetOf(match.Payload.Locality), match.Similarity));
        var brands = vocabulary.Expansions.Match(normalizedText, minSimilarity, minKeyLength)
            .Where(match => match.Payload.Kind == SynonymKinds.Brand)
            .Select(match => (Target: SuggestionIndex.BrandOf(match.Payload), match.Similarity));
        var resembled = categories.Concat(localities).Concat(brands)
            .OrderByDescending(match => match.Similarity)
            .ThenBy(match => match.Target, SuggestionIndex.TargetOrder)
            .Select(match => match.Target)
            .FirstOrDefault();
        return resembled is null ? null : SuggestionOf(resembled, nameLang);
    }

    private static Suggestion SuggestionOf(SuggestionTarget target, string nameLang) =>
        Suggestion.Of(SearchCards.NameIn(nameLang, target.NameEn, target.NameKn), target.Kind, target.Id);

    /// <summary>Suggestions in order, one per normalised text (two places can share a name), up to a limit.</summary>
    private sealed class SuggestionList(int maxCount)
    {
        private readonly List<Suggestion> items = [];
        private readonly HashSet<string> normalizedTexts = new(StringComparer.Ordinal);

        public IReadOnlyList<Suggestion> Items => items;

        public void AddAll(IEnumerable<Suggestion> suggestions)
        {
            foreach (var suggestion in suggestions)
            {
                if (items.Count == maxCount) return;
                if (normalizedTexts.Add(QueryText.Normalize(suggestion.Text))) items.Add(suggestion);
            }
        }
    }
}

/// <summary>
/// The signed-in user's recent searches (ENG-02, DEC-020) whose text, or a later word of it, starts with what is
/// typed, newest first. Reading them is best effort: SCR-MC-04 hides suggestions that fail, so a failure, or a check
/// or read slower than <see cref="SearchSuggestionOptions.RecentsTimeoutMs"/> (NFR-13 p95 ≤ 150 ms), is logged and
/// the vocabulary's suggestions answer alone.
/// </summary>
internal sealed class RecentSearchSuggestions(
    ISearchHistory history, SearchOptions options, SearchMetrics metrics, ILogger<RecentSearchSuggestions> logger)
{
    /// <summary>
    /// The caller, when they meet the default policy (a live session and the required consents, DEC-006): the
    /// endpoint is open to guests, so the gate has not run. Null for a guest, or when the check fails (logged).
    /// </summary>
    public async Task<Guid?> UserOfAsync(HttpContext context)
    {
        using var checkTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        checkTimeout.CancelAfter(options.Suggestions.RecentsTimeoutMs);
        try
        {
            return await SignedInUsers.ConsentedIdOfAsync(context, checkTimeout.Token);
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            // Expected while the database is slow: no stack trace on the hottest signed-in path. Warning, as the
            // probe fallback, because perf/lib/log-readers.sh counts "suggestions answer without" to fail a run that
            // skipped recents, and a quieter log level must not hide them.
            logger.LogWarning("Checking the caller's consents timed out; suggestions answer without recents");
            metrics.RecordSkipped(BestEffortWork.Recents);
            return null;
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Checking the caller's consents failed; suggestions answer without recents");
            metrics.RecordSkipped(BestEffortWork.Recents);
            return null;
        }
    }

    public async Task<IReadOnlyList<Suggestion>> FindAsync(Guid userId, string normalizedText, int maxCount,
        CancellationToken ct)
    {
        IReadOnlyList<RecentSearch> recentSearches;
        using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        readTimeout.CancelAfter(options.Suggestions.RecentsTimeoutMs);
        try
        {
            recentSearches = await history.RecentAsync(userId, readTimeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // As above: Warning without the stack trace, counted by perf/lib/log-readers.sh.
            logger.LogWarning("Reading recent searches timed out; suggestions answer without them");
            metrics.RecordSkipped(BestEffortWork.Recents);
            return [];
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Reading recent searches failed; suggestions answer without them");
            metrics.RecordSkipped(BestEffortWork.Recents);
            return [];
        }
        var wordStart = " " + normalizedText;
        return recentSearches
            .Where(recent => QueryText.Normalize(recent.QueryText) is var recentText
                && (recentText.StartsWith(normalizedText, StringComparison.Ordinal)
                    || recentText.Contains(wordStart, StringComparison.Ordinal)))
            .Take(maxCount)
            .Select(recent => Suggestion.Of(recent.QueryText, SuggestionKinds.Recent, recent.Id))
            .ToList();
    }
}
