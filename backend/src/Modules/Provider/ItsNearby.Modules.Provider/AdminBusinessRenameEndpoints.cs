using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff review of verified businesses' renames (ST-053 design §21.3, §24; DEC-055), beside the flagged-branch
/// checks: the list, one business of it in the list item's shape, and the decision. Every route needs
/// <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>: a live staff role and a session verified with the staff factor
/// (ST-091). Nothing here is stored by a browser or proxy. A decision's refusals come in this order: the policy, a
/// missing <c>Idempotency-Key</c> (400), the body (400), then under the lock 404, 403 and 409. No If-Match: the
/// request time in the body fences the decision, and the owner's other edits don't stale it.
/// </summary>
public static class AdminBusinessRenameEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var renames = app.MapGroup("/v1/admin/business-renames").WithTags("Admin")
            .RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin).AddEndpointFilter(AddNoStoreAsync);
        renames.MapGet("", async (string? cursor, HttpContext context, BusinessRenameQueue queue) =>
                Respond(context, await queue.RenamesAsync(cursor, context.RequestAborted)))
            .WithName("ListBusinessRenames").Produces<Page<RenameReviewItemDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        renames.MapGet("/{businessId:guid}", async (Guid businessId, HttpContext context, BusinessRenameQueue queue) =>
                Respond(context, await queue.RenameAsync(businessId, context.RequestAborted)))
            .WithName("GetBusinessRename").Produces<RenameReviewItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        renames.MapPost("/{businessId:guid}/decision", async (Guid businessId, RenameDecisionRequest request,
                HttpContext context, BusinessRenameDecider decider) =>
            {
                var decision = new BusinessRenameDecision(SignedInUsers.RequiredIdOf(context.User), businessId,
                    request);
                return Respond(context, await decider.DecideAsync(decision, context.RequestAborted));
            })
            .WithName("DecideBusinessRename").RequireIdempotencyKey().Produces<RenameDecisionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
