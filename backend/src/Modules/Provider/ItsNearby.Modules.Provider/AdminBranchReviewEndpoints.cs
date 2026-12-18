using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff checks of flagged branches (ST-051 slice 5, design §26.3, §26.4, §31), beside the verification queue:
/// each list, one branch of it in the list item's shape (for the console's detail view), and the decision.
/// Every route needs <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>: a live staff role and a session verified with
/// the staff factor (ST-091). Nothing here is stored by a browser or proxy. A decision's refusals come in architect
/// F8's order: the policy, a missing <c>Idempotency-Key</c> (400), a missing <c>If-Match</c> (428, here), the body
/// (400), then under the locks 404, 403 and 412.
/// </summary>
public static class AdminBranchReviewEndpoints
{
    private delegate Task<Result<BranchReviewDecisionDto>> Decide(BranchReviewDecision decision,
        CancellationToken ct);

    public static void Map(IEndpointRouteBuilder app)
    {
        var locations = StaffGroup(app, "/v1/admin/branch-locations");
        locations.MapGet("", async (string? cursor, HttpContext context, BranchReviewQueue queue) =>
                Respond(context, await queue.LocationsAsync(cursor, context.RequestAborted)))
            .WithName("ListBranchLocationReviews").Produces<Page<LocationReviewItemDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        locations.MapGet("/{branchId:guid}", async (Guid branchId, HttpContext context, BranchReviewQueue queue) =>
                Respond(context, await queue.LocationAsync(branchId, context.RequestAborted)))
            .WithName("GetBranchLocationReview").Produces<LocationReviewItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        MapDecision(locations, "DecideBranchLocationReview", decider => decider.DecideLocationAsync);

        var contacts = StaffGroup(app, "/v1/admin/branch-contacts");
        contacts.MapGet("", async (string? cursor, HttpContext context, BranchReviewQueue queue) =>
                Respond(context, await queue.ContactsAsync(cursor, context.RequestAborted)))
            .WithName("ListBranchContactReviews").Produces<Page<ContactReviewItemDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        contacts.MapGet("/{branchId:guid}", async (Guid branchId, HttpContext context, BranchReviewQueue queue) =>
                Respond(context, await queue.ContactAsync(branchId, context.RequestAborted)))
            .WithName("GetBranchContactReview").Produces<ContactReviewItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        MapDecision(contacts, "DecideBranchContactReview", decider => decider.DecideContactAsync);
    }

    private static RouteGroupBuilder StaffGroup(IEndpointRouteBuilder app, string prefix) =>
        app.MapGroup(prefix).WithTags("Admin").RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin)
            .AddEndpointFilter(AddNoStoreAsync);

    /// <summary>
    /// <c>POST {group}/{branchId}/decision</c>: If-Match names the branch version the staff member read (API-01.3),
    /// else 428; the answer is the branch's new version (architect F9).
    /// </summary>
    private static void MapDecision(RouteGroupBuilder group, string name,
        Func<BranchReviewDecider, Decide> decideOf) =>
        group.MapPost("/{branchId:guid}/decision", async (Guid branchId, BranchReviewDecisionRequest request,
                HttpContext context, BranchReviewDecider decider) =>
            {
                if (ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString()) is not { } version)
                    return Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
                        "Send If-Match with the branch version you read.",
                        StatusCodes.Status428PreconditionRequired));
                var decision = new BranchReviewDecision(SignedInUsers.RequiredIdOf(context.User), branchId, version,
                    request);
                return Respond(context, await decideOf(decider)(decision, context.RequestAborted));
            })
            .WithName(name).RequireIdempotencyKey().Produces<BranchReviewDecisionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
