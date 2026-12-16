using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Support;

/// <summary>
/// The staff grievance queue (API-90.21, OPS-01.7; ST-080 slice 2). Every route needs
/// <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>: a live staff role and a session verified with the staff
/// factor. Actions need If-Match with the version read (API-01.3, else 428); a decision also needs an
/// Idempotency-Key. Nothing here is stored by a browser or proxy.
/// </summary>
public static class AdminGrievanceEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var grievances = app.MapGroup("/v1/admin/grievances").WithTags("Admin")
            .RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin)
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });

        grievances.MapGet("", async ([AsParameters] GrievanceQuery query, HttpContext context,
                StaffGrievanceQueue queue) => Respond(context, await queue.ListAsync(query, context.RequestAborted)))
            .WithName("ListGrievances").Produces<Page<GrievanceSummaryDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        grievances.MapGet("/{id:guid}", async (Guid id, HttpContext context, StaffGrievanceQueue queue) =>
                Respond(context, await queue.GetAsync(Caller(context), id, context.RequestAborted)))
            .WithName("GetGrievance").Produces<GrievanceDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        grievances.MapPost("/{id:guid}/reveal-contact", async (Guid id, RevealContactRequest request,
                HttpContext context, GrievanceContactReveal reveal) =>
                Respond(context, await reveal.RevealAsync(Caller(context), id, request, context.RequestAborted)))
            .WithName("RevealGrievanceContact").Produces<GrievanceContactDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone).ProducesProblem(StatusCodes.Status429TooManyRequests);
        MapActions(grievances);
    }

    private static void MapActions(RouteGroupBuilder grievances)
    {
        grievances.MapPost("/{id:guid}/assign", (Guid id, AssignGrievanceRequest request, HttpContext context,
                StaffGrievanceActions actions) => WithVersionAsync(context, version =>
                actions.AssignAsync(Caller(context), id, version, request, context.RequestAborted)))
            .WithName("AssignGrievance").Produces<GrievanceDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        grievances.MapPost("/{id:guid}/acknowledge", (Guid id, HttpContext context, StaffGrievanceActions actions) =>
                WithVersionAsync(context, version =>
                    actions.AcknowledgeAsync(Caller(context), id, version, context.RequestAborted)))
            .WithName("AcknowledgeGrievance").Produces<GrievanceDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        grievances.MapPost("/{id:guid}/decision", (Guid id, DecideGrievanceRequest request, HttpContext context,
                StaffGrievanceActions actions) => WithVersionAsync(context, version =>
                actions.DecideAsync(Caller(context), id, version, request, context.RequestAborted)))
            .WithName("DecideGrievance").RequireIdempotencyKey().Produces<GrievanceDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<IResult> WithVersionAsync(HttpContext context,
        Func<int, Task<Result<GrievanceDto>>> action) =>
        int.TryParse(context.Request.Headers.IfMatch.ToString().Trim().Trim('"'), out var version) && version > 0
            ? Respond(context, await action(version))
            : Problems.ToResult(context, StaffGrievanceErrors.PreconditionRequired);

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);
}
