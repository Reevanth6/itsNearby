using System.Globalization;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The response of <c>GET /v1/search</c> (03 §4.7 SearchResponse): the search's result with the
/// <c>searchStateId</c> that replays this page (SRCH-06.1).
/// </summary>
public sealed record SearchResponse(
    QuerySummary Query,
    SearchLocation Location,
    IReadOnlyList<ResultCard> Results,
    string? NextCursor,
    string SearchStateId,
    SearchMeta Meta,
    IReadOnlyList<string> Notices);

/// <summary>
/// What <c>GET /v1/search</c> works with, bound from DI as one parameter so the handler keeps few (CS-13).
/// </summary>
internal sealed record SearchEndpointServices(
    ISearchService Search, SearchRequestReader Reader, SearchHistoryRecorder History, ZeroResultLog ZeroResults,
    SearchedNameCounter SearchedNames, ContactViewers Viewers);

/// <summary>
/// API-20.1 <c>GET /v1/search</c> (ST-032) and API-20.2 <c>GET /v1/search/suggestions</c> (ST-033), open to guests
/// (ID-01.1). Search answers depend on the caller's location and on whether they are signed in (the depth cap), so
/// they are never cached by clients or proxies (<c>Cache-Control: no-store</c>; the page-one cache comes later,
/// DEC-025).
/// </summary>
public static class SearchEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/search", SearchAsync).WithTags("Search").WithName("Search").AllowAnonymous()
            .Produces<SearchResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        app.MapGet("/v1/search/suggestions", SuggestAsync).WithTags("Search").WithName("SearchSuggestions")
            .AllowAnonymous().Produces<SuggestionsResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// A guest's answer depends only on <c>q</c> and <c>lang</c>, so browsers and the CDN keep it for
    /// <see cref="SearchSuggestionOptions.CacheSeconds"/> (07 §6: by prefix and lang, 5 min); a signed-in answer may
    /// have the user's recent searches, so nothing stores it. <c>Vary: Authorization</c> keeps one from answering the
    /// other. Recent searches are only for a user who has given the required consents (DEC-006).
    /// </summary>
    private static async Task<IResult> SuggestAsync([AsParameters] SuggestionParameters parameters,
        HttpContext context, SearchSuggester suggester, SearchRequestReader reader)
    {
        context.Response.Headers.CacheControl = "no-store";
        var text = SearchRequestReader.TextOf(parameters.Q);
        if (reader.QueryError(text) is { } error)
            return Problems.ToResult(context, SearchRequestReader.Invalid(error));

        // Text too short to suggest anything never pays for the caller's policy check.
        var userId = suggester.IsLongEnoughToSuggest(text) ? await suggester.RecentSearchesUserOfAsync(context) : null;
        var suggestions = await suggester.SuggestAsync(
            new SuggestionRequest(text, SearchRequestReader.LangOf(parameters.Lang), userId), context.RequestAborted);
        if (SignedInUsers.IdOf(context.User) is null)
        {
            context.Response.Headers.CacheControl = $"public, max-age={suggester.CacheSeconds}";
            context.Response.Headers.Vary = "Authorization";
        }
        return Results.Ok(suggestions);
    }

    /// <summary>
    /// An answered first page goes to a signed-in user's history (<see cref="SearchHistoryRecorder"/>) and, when it
    /// found nothing, to the anonymous zero-result counts (<see cref="ZeroResultLog"/>), and, when it was understood
    /// as a catalog name, to the anonymous counts of searched names (<see cref="SearchedNameCounter"/>); all best
    /// effort. The privacy canary's searches (ST-082 design §11) go to none of them, so search data and insights are
    /// not skewed by them.
    /// </summary>
    private static async Task<IResult> SearchAsync([AsParameters] SearchParameters parameters, HttpContext context,
        [AsParameters] SearchEndpointServices services)
    {
        context.Response.Headers.CacheControl = "no-store";
        var isSignedIn = context.User.Identities.Any(identity => identity.IsAuthenticated);
        var request = services.Reader.Read(parameters, isSignedIn);
        if (!request.IsSuccess) return Problems.ToResult(context, request.Error);
        var query = CanaryRequests.IsCanary(context) ? request.Value with { IsCanary = true } : request.Value;

        // ST-041: the caller check runs beside ranking; it never throws but when the request is aborted, and every
        // path awaits it, so its connection never outlives the request (architect review ST-041, CS-41). Two rules
        // hold while it runs: nothing writes the response before it ends, since it reads the HttpContext from
        // another task (CS-43); and a signed-in search holds two pooled connections at once, which the pool's size
        // must allow for (developer notes, ST-041).
        var contactViewer = services.Viewers.ViewerOfAsync(context);
        try
        {
            return await AnswerAsync(parameters, context, services, query, contactViewer);
        }
        finally
        {
            await ((Task)contactViewer).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static async Task<IResult> AnswerAsync(SearchParameters parameters, HttpContext context,
        SearchEndpointServices services, SearchQuery query, Task<Guid?> contactViewer)
    {
        var outcome = await services.Search.SearchAsync(query, contactViewer, context.RequestAborted);
        if (!outcome.IsAnswered) return RefusalOf(context, outcome.Error);
        var result = outcome.Result;
        var viewer = await contactViewer;
        services.Viewers.RecordPhonesShown(viewer, result.Results.Count(card => card.PrimaryPhone is not null));
        if (query.IsCanary) return Answer(services, query, result);
        // Each is bounded (BestEffortWriter); at the same time, so the answer waits for the slower one, not for both.
        await Task.WhenAll(
            services.History.RecordAsync(viewer, parameters, query, context.RequestAborted),
            services.ZeroResults.RecordAsync(parameters, query, result, context.RequestAborted),
            // The client's address as the rate limiter sees it: forwarded only by a trusted proxy (03 §1.4 step 1).
            services.SearchedNames.RecordAsync(context.Connection.RemoteIpAddress, parameters, query, result,
                context.RequestAborted));
        return Answer(services, query, result);
    }

    private static IResult Answer(SearchEndpointServices services, SearchQuery query, SearchResult result) =>
        Results.Ok(new SearchResponse(result.Query, result.Location, result.Results, result.NextCursor,
            services.Reader.StateOf(query), result.Meta, result.Notices));

    internal static IResult RefusalOf(HttpContext context, SearchError error)
    {
        if (error.RetryAfterSeconds is { } retryAfterSeconds)
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return Problems.ToResult(context, SearchRequestReader.ToError(error));
    }
}
