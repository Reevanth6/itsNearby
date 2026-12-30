using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Trust.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>Where a search looks from, and which radius it settled on.</summary>
internal sealed record SearchScope(SearchPoint Origin, OriginSource OriginSource, int RadiusKm, bool IsManual);

/// <summary>
/// The Postgres search (ADR-05; 01 §3.2 steps 9–12, 07 SR-2): understand the query, settle the origin, find the radius
/// and its candidates (<see cref="CandidateFinder"/>), rank them, give the page its branch details from the Provider
/// module (07 SR-2 step 4, ST-040 slice 2), and answer it with a sealed cursor. The page-one cache comes later
/// (DEC-025).
/// </summary>
internal sealed class SearchService(
    QueryVocabularyCache vocabularies, QueryReader reader, CandidateFinder candidates,
    SearchCollaborators collaborators) : ISearchService
{
    public async Task<SearchOutcome> SearchAsync(SearchQuery query, Task<Guid?> contactViewer, CancellationToken ct)
    {
        var vocabulary = await vocabularies.GetAsync(ct);
        var cursor = query.Cursor is { } token ? collaborators.Tokens.ReadCursor(token) : null;
        if (RefusalOf(query, cursor, vocabulary) is { } refusal) return SearchOutcome.Refused(refusal);

        var typed = ReadingOf(query, cursor, vocabulary);
        if (OriginOf(query, typed, vocabulary) is not { } originAndSource)
            return SearchOutcome.Refused(SearchErrors.OriginRequired);

        var (origin, originSource) = originAndSource;
        // One moment for the filters and the cards, so every card a filter let through shows what it passed.
        var now = collaborators.Clock.UtcNow;
        var rankedAt = cursor?.RankedAt ?? now;
        SearchLook LookFor(QueryInterpretation? words) =>
            new(words, SearchPlanner.PlanOf(words, query, origin, vocabulary, now));
        // A later page is of what the first one searched for: it never looks again (DEC-110).
        var secondLooks = cursor is null && typed is not null
            ? SecondLooksOf(typed, vocabulary, query.QueryPlace, LookFor)
            : SecondLooks.None;
        var firstLook = LookFor(typed);
        if (await candidates.FindAsync(firstLook.Plan, cursor?.RadiusKm ?? FixedRadiusOf(query), secondLooks, ct)
            is not { } ring)
            return SearchOutcome.Refused(SearchErrors.TooBusy(collaborators.Options.BusyRetryAfterSeconds));

        var (interpretation, plan) = ring.SecondLook ?? firstLook;
        var scope = new SearchScope(origin, originSource, ring.RadiusKm, query.RadiusKm.HasValue);
        var ranked = collaborators.Ranker.Rank(ring.Candidates, new RankingContext(scope.RadiusKm, rankedAt,
            SearchPlanner.IsProductSearch(interpretation, query, vocabulary), query.Filters.ResultKinds, query.Sort,
            vocabulary)
        {
            ListsShops = plan.ListsShops,
            // Between the search's own reads, so that it still holds one connection at a time (DEC-025).
            SeriouslyReported = await collaborators.SeriousReports.SubjectsAsync(rankedAt, ct)
        });

        var page = PageOf(ranked, query, cursor);
        // The caller check ran beside ranking; phones come in the cards' own round trip (architect review ST-041).
        var mayViewContacts = await contactViewer is not null;
        var (branches, offerPrices, rentals) =
            await CardDetailsOfAsync(page.Results, query.Lang, now, mayViewContacts, ct);
        var result = collaborators.Results.ResultOf(new SearchAnswer(query, interpretation, scope,
            ShownResults(page.Results, branches), branches,
            page.NextCursor is null
                ? null
                : collaborators.Tokens.WriteCursor(new SearchCursor(SearchTokens.RequestHashOf(query),
                    scope.RadiusKm, rankedAt, page.NextCursor, page.ReturnedCount)
                {
                    SecondLookText = interpretation?.SearchedFor?.Text
                }), mayViewContacts)
        {
            OfferPrices = offerPrices,
            Rentals = rentals
        }, vocabulary, rankedAt);
        if (cursor is null && interpretation is not null && !query.IsCanary)
            await collaborators.InterpretationLog.MaybeRecordAsync(interpretation, ranked, scope.RadiusKm, ct);
        return SearchOutcome.Of(result);
    }

    /// <summary>
    /// The query's words; on a later page of a second look, the ones its first page searched for (DEC-110). Null for a
    /// browse.
    /// </summary>
    private QueryInterpretation? ReadingOf(SearchQuery query, SearchCursor? cursor, QueryVocabulary vocabulary)
    {
        if (query.Q.Length == 0) return null;
        var typed = reader.Read(query.Q, vocabulary, query.QueryPlace);
        return cursor?.SecondLookText is { } text
            ? reader.ReadAgain(typed, text, vocabulary, query.QueryPlace)
            : typed;
    }

    private SecondLooks SecondLooksOf(QueryInterpretation typed, QueryVocabulary vocabulary, QueryPlaceChoice? place,
        Func<QueryInterpretation, SearchLook> lookFor) =>
        new(reader.SecondReadingsOf(typed, vocabulary, place).Select(lookFor))
        {
            OfListedWords = typed.ListedWordsQuestion is not { } question
                ? null
                : new ListedWordsLook(question.AskedWords, listedWords =>
                    question.TextWith(listedWords) is { } text
                    && reader.SecondReadingOf(typed, text, vocabulary, place) is { } again
                        ? lookFor(again)
                        : null)
        };

    /// <summary>
    /// The page's branch details from the Provider module, then its offers' price details (ST-060 design §13.6), then
    /// its rentals from Catalog (ST-112), which reads nothing when no offer is in a rental category. One after the
    /// other, so a search holds one pooled connection at a time and DEC-025's admission limit stays the bound on
    /// connections (security review C-16); the price read is a primary-key read of at most a page's offers.
    /// </summary>
    private async Task<(IReadOnlyDictionary<Guid, BranchCard>, IReadOnlyDictionary<Guid, OfferPriceDetails>,
            IReadOnlyDictionary<Guid, RentalCard>)>
        CardDetailsOfAsync(IReadOnlyList<RankedResult> results, string lang, DateTimeOffset now, bool mayViewContacts,
            CancellationToken ct)
    {
        var branches = await collaborators.BranchCards.ReadAsync(new BranchCardRequest(
            results.Select(result => result.Candidate.BranchId).Distinct().ToList(), lang, now, mayViewContacts), ct);
        var offers = results.Where(result => result.Kind == ResultKind.ExactOffer).Select(result => result.Candidate)
            .ToList();
        var offerPrices = await collaborators.OfferPrices.ReadAsync(offers.Select(offer => offer.Id).ToList(), ct);
        var rentals = await collaborators.Rentals.ReadAsync(
            offers.Select(offer => new RentalQuestion(offer.Id, offer.CategoryIds)).ToList(), now, ct);
        return (branches, offerPrices, rentals);
    }

    /// <summary>
    /// 01 §3.2 step 1: a query or a category to browse is needed, but for the home's "Nearby". A cursor that is
    /// invalid, expired or from another search is refused, as is a guest's cursor past the guest cap (SRCH-X4:
    /// <c>401 sign_in_required</c>); and ids the taxonomy doesn't know.
    /// </summary>
    private SearchError? RefusalOf(SearchQuery query, SearchCursor? cursor, QueryVocabulary vocabulary)
    {
        if (query is { Q.Length: 0, Filters.CategoryId: null, IsNearby: false })
            return SearchErrors.QueryOrCategoryRequired;
        if (query.Cursor is not null
            && (cursor is null || cursor.RequestHash != SearchTokens.RequestHashOf(query)))
            return SearchErrors.InvalidCursor;
        if (cursor is not null && !query.IsSignedIn
            && cursor.ReturnedCount >= collaborators.Options.Paging.GuestMaxResults)
            return SearchErrors.SignInRequired;
        if (query.LocalityId is { } localityId && !vocabulary.LocalitiesById.ContainsKey(localityId))
            return SearchErrors.UnknownLocality;
        if (query.Filters.CategoryId is { } categoryId && !vocabulary.CategoriesById.ContainsKey(categoryId))
            return SearchErrors.UnknownCategory;
        return null;
    }

    /// <summary>
    /// LOC-01.9, SRCH-03.1: a place applied from the query wins, unless the visitor turned it off (DEC-026 item 4);
    /// else the locality sent, else the point sent. With none there is no origin (DEC-016: the client asks for an
    /// area first).
    /// </summary>
    private static (SearchPoint, OriginSource)? OriginOf(SearchQuery query, QueryInterpretation? interpretation,
        QueryVocabulary vocabulary)
    {
        if (interpretation?.Location is { } place)
            return (new SearchPoint(place.Lat, place.Lon), OriginSource.QueryText);
        if (query.LocalityId is { } localityId)
        {
            var locality = vocabulary.LocalitiesById[localityId];
            return (new SearchPoint(locality.Lat, locality.Lon), OriginSource.Manual);
        }
        return query is { Lat: { } lat, Lon: { } lon } ? (new SearchPoint(lat, lon), OriginSource.Device) : null;
    }

    /// <summary>
    /// LOC-03, 01 §3.4: a manual radius exactly; with auto-expansion off, the first ring; else none, and the ladder
    /// decides.
    /// </summary>
    private int? FixedRadiusOf(SearchQuery query)
    {
        if (query.RadiusKm is { } manualRadiusKm) return manualRadiusKm;
        return query.AutoExpand ? null : collaborators.Options.Expansion.Ladder[0];
    }

    /// <summary>
    /// 07 SR-5, SRCH-X4: the results after the cursor, at most the page size and never past the caller's cap (guests
    /// 200, signed-in users 1,000). The next cursor is where this page ended, when more results exist; at the
    /// signed-in cap there is none. A guest at the guest cap still gets one, and using it answers
    /// <c>sign_in_required</c>.
    /// </summary>
    private ResultPage PageOf(IReadOnlyList<RankedResult> ranked, SearchQuery query, SearchCursor? cursor)
    {
        var paging = collaborators.Options.Paging;
        var returnedBefore = cursor?.ReturnedCount ?? 0;
        var cap = query.IsSignedIn ? paging.SignedInMaxResults : paging.GuestMaxResults;
        var remaining = ranked.Where(result => cursor is null || result.Position.CompareTo(cursor.After) > 0).ToList();
        var results = remaining.Take(Math.Min(query.Limit, cap - returnedBefore)).ToList();
        var returnedCount = returnedBefore + results.Count;
        var hasMore = remaining.Count > results.Count && results.Count > 0;
        var isPastCap = query.IsSignedIn && returnedCount >= paging.SignedInMaxResults;
        return new ResultPage(results, hasMore && !isPastCap ? results[^1].Position : null, returnedCount);
    }

    /// <summary>
    /// The page's results whose branch is still public: one the Provider module no longer finds was unpublished,
    /// suspended or archived since it was indexed, and its profile answers 404, so its card isn't shown (security
    /// review ST-040 S-6). The cursor still continues after the last ranked result, so no page repeats or skips one.
    /// </summary>
    private static List<RankedResult> ShownResults(IReadOnlyList<RankedResult> results,
        IReadOnlyDictionary<Guid, BranchCard> branches) =>
        results.Where(result => branches.ContainsKey(result.Candidate.BranchId)).ToList();

    private sealed record ResultPage(
        IReadOnlyList<RankedResult> Results, ResultPosition? NextCursor, int ReturnedCount);
}

/// <summary>What the search service uses besides the vocabulary and the documents.</summary>
internal sealed record SearchCollaborators(
    SearchOptions Options, SearchTokens Tokens, SearchRanker Ranker, SearchResults Results,
    QueryInterpretationLog InterpretationLog, IClock Clock, IBranchCardSource BranchCards,
    IOfferCardPrices OfferPrices, IRentalCardSource Rentals, ISeriousReports SeriousReports);

/// <summary>Search's refusals (03 §4.2 codes).</summary>
internal static class SearchErrors
{
    public static readonly SearchError InvalidCursor = new(ErrorCodes.InvalidCursor,
        "The cursor or search state is not valid or has expired; start the search again.", 400);

    public static readonly SearchError SignInRequired = new(ErrorCodes.SignInRequired,
        "Sign in to see more results.", 401);

    public static readonly SearchError QueryOrCategoryRequired = new(ErrorCodes.ValidationFailed,
        "q or categoryId is required.", 400);

    public static readonly SearchError OriginRequired = new(ErrorCodes.ValidationFailed,
        "lat and lon, or localityId, are required unless the query names a place and queryPlace isn't OFF.", 400);

    public static readonly SearchError UnknownLocality = new(ErrorCodes.ValidationFailed,
        "localityId is not a known locality.", 400);

    public static readonly SearchError UnknownCategory = new(ErrorCodes.ValidationFailed,
        "categoryId is not a known category.", 400);

    /// <summary>DEC-025 item 2: the database can't answer in time now, and may after a pause.</summary>
    public static SearchError TooBusy(int retryAfterSeconds) => new(ErrorCodes.DependencyUnavailable,
        "Search is busy right now. Try again in a moment.", 503, retryAfterSeconds);
}
