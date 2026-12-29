using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff review of businesses' links (ST-121 design §5, DEC-107), as that of their names: the list, one business
/// of it, the decision, and the removal of an approved link. Every route needs
/// <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>: a live staff role and a session verified with the staff factor
/// (ST-091). Nothing here is stored by a browser or proxy. No If-Match: the body names the link that was read, and
/// the owner's other edits don't stale it.
/// </summary>
public static class AdminBusinessWebsiteEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var websites = app.MapGroup("/v1/admin/business-websites").WithTags("Admin")
            .RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin).AddEndpointFilter(AddNoStoreAsync);
        websites.MapGet("", async (string? cursor, HttpContext context, BusinessWebsiteQueue queue) =>
                Respond(context, await queue.WebsitesAsync(cursor, context.RequestAborted)))
            .WithName("ListBusinessWebsites").Produces<Page<WebsiteReviewItemDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        websites.MapGet("/{businessId:guid}", async (Guid businessId, HttpContext context,
                BusinessWebsiteQueue queue) =>
                Respond(context, await queue.WebsiteAsync(businessId, context.RequestAborted)))
            .WithName("GetBusinessWebsite").Produces<WebsiteReviewItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        Described(websites.MapPost("/{businessId:guid}/decision", async (Guid businessId,
                    WebsiteDecisionRequest request, HttpContext context, BusinessWebsiteDecider decider) =>
                Respond(context, await decider.DecideAsync(CommandOf(context, businessId, request),
                    context.RequestAborted))), "DecideBusinessWebsite")
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        Described(websites.MapPost("/{businessId:guid}/removal", async (Guid businessId,
                WebsiteRemovalRequest request, HttpContext context, BusinessWebsiteDecider decider) =>
            Respond(context, await decider.RemoveAsync(CommandOf(context, businessId, request),
                context.RequestAborted))), "RemoveBusinessWebsite");
    }

    private static BusinessWebsiteCommand<TRequest> CommandOf<TRequest>(HttpContext context, Guid businessId,
        TRequest request) => new(SignedInUsers.RequiredIdOf(context.User), businessId, request);

    private static RouteHandlerBuilder Described(RouteHandlerBuilder endpoint, string name) =>
        endpoint.WithName(name).RequireIdempotencyKey().Produces<WebsiteDecisionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
