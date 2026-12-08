using ItsNearby.Infrastructure;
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

/// <summary>What <c>GET /v1/search</c> works with: one parameter, so the handler stays short (CS-14).</summary>
internal sealed record SearchEndpointServices(
    ISearchService Search, SearchRequestReader Reader, SearchHistoryRecorder History);

/// <summary>
/// API-20.1 <c>GET /v1/search</c> (ST-032) and API-20.2 <c>GET /v1/search/suggestions</c> (ST-033), open to guests
/// (ID-01.1). Search answers depend on the caller's location and on whether they are signed in (the depth cap), so
/// they are never cached by clients or proxies (<c>Cache-Control: no-store</c>; the page-one cache comes with ST-034,
/// DEC-019).
/// </summary>
public static class SearchEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/search", SearchAsync).WithTags("Search").WithName("Search").AllowAnonymous()
            .Produces<SearchResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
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

        var userId = await SignedInUsers.ConsentedIdOfAsync(context);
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
    /// A signed-in user's answered first page goes to their history (<see cref="SearchHistoryRecorder"/>) once they
    /// have given the required consents (DEC-006, LEG-02): the endpoint is open to guests, so the gate is checked here.
    /// </summary>
    private static async Task<IResult> SearchAsync([AsParameters] SearchParameters parameters, HttpContext context,
        SearchEndpointServices services)
    {
        context.Response.Headers.CacheControl = "no-store";
        var isSignedIn = context.User.Identities.Any(identity => identity.IsAuthenticated);
        var request = services.Reader.Read(parameters, isSignedIn);
        if (!request.IsSuccess) return Problems.ToResult(context, request.Error);

        var outcome = await services.Search.SearchAsync(request.Value, context.RequestAborted);
        if (!outcome.IsAnswered) return Problems.ToResult(context, SearchRequestReader.ToError(outcome.Error));
        if (await SignedInUsers.ConsentedIdOfAsync(context) is { } userId)
            await services.History.RecordAsync(userId, parameters, request.Value, context.RequestAborted);
        var result = outcome.Result;
        return Results.Ok(new SearchResponse(result.Query, result.Location, result.Results, result.NextCursor,
            services.Reader.StateOf(request.Value), result.Meta, result.Notices));
    }
}
