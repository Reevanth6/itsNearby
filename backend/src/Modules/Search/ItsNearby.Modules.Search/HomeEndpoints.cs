using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The query string of <c>GET /v1/discovery/home</c> (API-20.5): where from, as <c>lat</c> and <c>lon</c> or a
/// <c>localityId</c>, and the language of the names.
/// </summary>
public sealed class HomeParameters
{
    public double? Lat { get; set; }
    public double? Lon { get; set; }
    public Guid? LocalityId { get; set; }
    public string? Lang { get; set; }
}

/// <summary>
/// The response of <c>GET /v1/discovery/home</c> (API-20.5): the verified businesses near the origin, in the search's
/// order (ENG-01: by relevance and freshness, never by plan). DEC-104 item 4: the category shortcuts have their own
/// endpoint, and there is no <c>recentlyUpdated</c> yet.
/// </summary>
public sealed record HomeResponse(IReadOnlyList<ResultCard> Nearby);

/// <summary>
/// API-20.5 <c>GET /v1/discovery/home</c> (ENG-01, ST-119), open to guests (ID-01.1). It is the search's own answer
/// for a browse around the origin (<see cref="SearchRequestReader.ReadNearby"/>), so a shop's place, state and labels
/// are what a search shows. It leaves no trace: no history, no counts and no interpretation sample. The answer depends
/// on where the caller is, so nothing stores it.
/// </summary>
public static class HomeEndpoints
{
    /// <summary>The home shows no phone number, signed in or not.</summary>
    private static readonly Task<Guid?> NoContactViewer = Task.FromResult<Guid?>(null);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/v1/discovery/home", HomeAsync).WithTags("Search").WithName("DiscoveryHome").AllowAnonymous()
            .Produces<HomeResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    private static async Task<IResult> HomeAsync([AsParameters] HomeParameters parameters, HttpContext context,
        ISearchService search, SearchRequestReader reader)
    {
        context.Response.Headers.CacheControl = "no-store";
        var request = reader.ReadNearby(parameters);
        if (!request.IsSuccess) return Problems.ToResult(context, request.Error);
        var outcome = await search.SearchAsync(request.Value, NoContactViewer, context.RequestAborted);
        return outcome.IsAnswered
            ? Results.Ok(new HomeResponse(outcome.Result.Results))
            : SearchEndpoints.RefusalOf(context, outcome.Error);
    }
}
