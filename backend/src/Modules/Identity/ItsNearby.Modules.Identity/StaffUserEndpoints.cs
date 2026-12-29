using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static ItsNearby.Modules.Identity.IdentityHttp;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-90.15 (ST-081 design §3, §5): a PLATFORM_ADMIN alone. The search is a POST so that no phone number is in an
/// address. Nothing here is stored by a browser or proxy.
/// </summary>
public static class StaffUserEndpoints
{
    private delegate Task<Outcome<UserStatusDto>> Change(EnforcingAdmin admin, Guid userId,
        EnforcementRequest request, CancellationToken ct);

    public static void Map(IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/v1/admin/users").WithTags("Admin")
            .RequireAuthorization(StaffAccess.PlatformAdminOnly).AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });
        users.MapPost("/search", async (FindUserRequest request, HttpContext context, StaffUserService service) =>
                Respond(context, await service.FindAsync(Callers.Of(context.User).UserId, request,
                    context.RequestAborted), Results.Ok))
            .WithName("FindUser").Produces<FoundUserDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status429TooManyRequests);
        users.MapGet("/{id:guid}", async (Guid id, HttpContext context, StaffUserService service) =>
                Respond(context, await service.GetAsync(Callers.Of(context.User).UserId, id, context.RequestAborted),
                    Results.Ok))
            .WithName("GetUserForStaff").Produces<StaffUserDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        MapChange(users, "/{id:guid}/lock", "LockUser", service => service.LockAsync);
        MapChange(users, "/{id:guid}/unlock", "UnlockUser", service => service.UnlockAsync);
    }

    private static void MapChange(RouteGroupBuilder users, string route, string name,
        Func<StaffUserService, Change> changeOf) =>
        users.MapPost(route, async (Guid id, EnforcementRequest request, HttpContext context,
                StaffUserService service) =>
            {
                var caller = Callers.Of(context.User);
                var admin = new EnforcingAdmin(caller.UserId, caller.SessionId,
                    context.Request.Headers[MeEndpoints.StepUpTokenHeader].ToString());
                return Respond(context, await changeOf(service)(admin, id, request, context.RequestAborted),
                    Results.Ok);
            })
            .WithName(name).RequireIdempotencyKey().Produces<UserStatusDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
}
