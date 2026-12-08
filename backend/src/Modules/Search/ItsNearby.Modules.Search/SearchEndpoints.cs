using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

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
/// API-20.1 <c>GET /v1/search</c> (ST-032), open to guests (ID-01.1). Answers depend on the caller's location and on
/// whether they are signed in (the depth cap), so they are never cached by clients or proxies
/// (<c>Cache-Control: no-store</c>; the page-one cache comes with ST-034, DEC-019).
/// </summary>
public static class SearchEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/search", SearchAsync).WithTags("Search").WithName("Search").AllowAnonymous()
            .Produces<SearchResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> SearchAsync([AsParameters] SearchParameters parameters, HttpContext context,
        ISearchService search, SearchRequestReader reader)
    {
        context.Response.Headers.CacheControl = "no-store";
        var isSignedIn = context.User.Identities.Any(identity => identity.IsAuthenticated);
        var request = reader.Read(parameters, isSignedIn);
        if (request.Value is not { } query) return Problems.ToResult(context, request.Error!);

        var outcome = await search.SearchAsync(query, context.RequestAborted);
        if (outcome.Result is not { } result)
            return Problems.ToResult(context, SearchRequestReader.ToError(outcome.Error!));
        return Results.Ok(new SearchResponse(result.Query, result.Location, result.Results, result.NextCursor,
            reader.StateOf(query), result.Meta, result.Notices));
    }
}

/// <summary>Stops startup when the local development signing key reaches any other environment (ARC-08.2).</summary>
internal sealed class SearchSecretsGuard(IHostEnvironment environment, SearchOptions options) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        SecretRules.EnsureNotLocalDevelopment(environment, options.StateSigningKey);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
