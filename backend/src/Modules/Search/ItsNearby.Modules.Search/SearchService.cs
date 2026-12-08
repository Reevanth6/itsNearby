using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>Where a search looks from, and which radius it settled on.</summary>
internal sealed record SearchScope(SearchPoint Origin, OriginSource OriginSource, int RadiusKm, bool IsManual);

/// <summary>
/// The Postgres search (ADR-05; 01 §3.2 steps 9–12, 07 SR-2): understand the query, settle the origin and the radius
/// (probe, then rank), rank the candidates, and answer one page with a signed cursor. Branch details come with ST-040
/// and ST-051, and the page-one cache with ST-034 (DEC-019).
/// </summary>
internal sealed class SearchService(
    QueryVocabularyCache vocabularies, SearchQueryOptions queryOptions, ISearchDocumentStore store,
    SearchCollaborators collaborators) : ISearchService
{
    public async Task<SearchOutcome> SearchAsync(SearchQuery query, CancellationToken ct)
    {
        var vocabulary = await vocabularies.GetAsync(ct);
        var cursor = query.Cursor is { } token ? collaborators.Tokens.ReadCursor(token) : null;
        if (RefusalOf(query, cursor, vocabulary) is { } refusal) return SearchOutcome.Refused(refusal);

        var interpretation = query.Q.Length > 0 ? QueryInterpreter.Interpret(query.Q, vocabulary, queryOptions) : null;
        if (OriginOf(query, interpretation, vocabulary) is not { } originAndSource)
            return SearchOutcome.Refused(SearchErrors.OriginRequired);

        var (origin, originSource) = originAndSource;
        var rankedAt = cursor?.RankedAt ?? collaborators.Clock.UtcNow;
        var plan = SearchPlanner.PlanOf(interpretation, query, origin, vocabulary, collaborators.Clock.UtcNow);
        var radiusKm = cursor?.RadiusKm ?? await RadiusOfAsync(query, plan, ct);
        var scope = new SearchScope(origin, originSource, radiusKm, query.RadiusKm.HasValue);
        var candidates = await store.FindCandidatesAsync(plan, scope.RadiusKm, ct);
        var ranked = collaborators.Ranker.Rank(candidates, new RankingContext(scope.RadiusKm, rankedAt,
            SearchPlanner.IsProductSearch(interpretation, query, vocabulary), query.Filters.ResultKinds, query.Sort,
            vocabulary));

        var page = PageOf(ranked, query, cursor);
        var result = collaborators.Results.ResultOf(new SearchAnswer(query, interpretation, scope, page.Results,
            page.NextCursor is null ? null : collaborators.Tokens.WriteCursor(SearchTokens.RequestHashOf(query),
                scope.RadiusKm, rankedAt, page.NextCursor, page.ReturnedCount)), vocabulary, rankedAt);
        if (cursor is null && interpretation is not null)
            await collaborators.InterpretationLog.MaybeRecordAsync(interpretation, ranked, scope.RadiusKm, ct);
        return SearchOutcome.Of(result);
    }

    /// <summary>
    /// 01 §3.2 step 1: a query or a category to browse is needed. A cursor that is invalid, expired or from another
    /// search is refused, as is a guest's cursor past the guest cap (SRCH-X4: <c>401 sign_in_required</c>); and ids
    /// the taxonomy doesn't know.
    /// </summary>
    private SearchError? RefusalOf(SearchQuery query, SearchCursor? cursor, QueryVocabulary vocabulary)
    {
        if (query.Q.Length == 0 && query.Filters.CategoryId is null) return SearchErrors.QueryOrCategoryRequired;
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
    /// LOC-01.9, SRCH-03.1: a place applied from the query wins; else the locality sent, else the point sent. With
    /// none there is no origin (DEC-016: the client asks for an area first).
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
    /// LOC-03, 01 §3.4, 07 SR-2: a manual radius exactly; with auto-expansion off, the first ring; else the first ring
    /// of the ladder with enough results, or the last. A probe slower than <see cref="SearchOptions.ProbeTimeoutMs"/>
    /// is abandoned and the search runs at <see cref="SearchExpansion.ProbeFallbackKm"/> (07 SR-7).
    /// </summary>
    private async Task<int> RadiusOfAsync(SearchQuery query, SearchPlan plan, CancellationToken ct)
    {
        var expansion = collaborators.Options.Expansion;
        if (query.RadiusKm is { } manualRadiusKm) return manualRadiusKm;
        if (!query.AutoExpand) return expansion.Ladder[0];

        using var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        probeTimeout.CancelAfter(collaborators.Options.ProbeTimeoutMs);
        try
        {
            var rings = await store.ProbeAsync(plan, expansion.Ladder, probeTimeout.Token);
            // Either count reaching its minimum makes a ring enough (RingCount says when ExactCount is exact).
            return rings.FirstOrDefault(ring => ring.FirstPartyCount >= expansion.MinCount
                                                || ring.ExactCount >= expansion.MinExact)?.RadiusKm
                   ?? expansion.Ladder[^1];
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // perf/run.sh counts this message's "Search probe passed" to fail a search perf run that fell back.
            collaborators.Logger.LogWarning("Search probe passed {ProbeTimeoutMs} ms; searching at {RadiusKm} km",
                collaborators.Options.ProbeTimeoutMs, expansion.ProbeFallbackKm);
            return expansion.ProbeFallbackKm;
        }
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

    private sealed record ResultPage(
        IReadOnlyList<RankedResult> Results, ResultPosition? NextCursor, int ReturnedCount);
}

/// <summary>What the search service uses besides the vocabulary and the documents.</summary>
internal sealed record SearchCollaborators(
    SearchOptions Options, SearchTokens Tokens, SearchRanker Ranker, SearchResults Results,
    QueryInterpretationLog InterpretationLog, IClock Clock, ILogger<SearchService> Logger);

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
        "lat and lon, or localityId, are required unless the query names a place.", 400);

    public static readonly SearchError UnknownLocality = new(ErrorCodes.ValidationFailed,
        "localityId is not a known locality.", 400);

    public static readonly SearchError UnknownCategory = new(ErrorCodes.ValidationFailed,
        "categoryId is not a known category.", 400);
}
