using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Search;

/// <summary>
/// DEC-020 part 4: <c>GET /v1/admin/search/zero-results</c> (<see cref="ZeroResultReport"/>) for moderators and
/// platform admins (03 §4.15 "M/A", <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>). Not in 03 §4.15 yet
/// (ST-086). Never stored by a browser or proxy.
/// </summary>
public static class SearchAdminEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/v1/admin/search/zero-results", ZeroResultsAsync).WithTags("Admin")
            .WithName("ListZeroResultSearches").RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin)
            .Produces<ZeroResultReportResponse>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);

    private static async Task<IResult> ZeroResultsAsync([AsParameters] ZeroResultReportParameters parameters,
        HttpContext context, ZeroResultReport report)
    {
        context.Response.Headers.CacheControl = "no-store";
        var answer = await report.ReadAsync(parameters, context.RequestAborted);
        return answer.IsSuccess ? Results.Ok(answer.Value) : Problems.ToResult(context, answer.Error);
    }
}
