using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-90.14 (ST-081 design §4): a PLATFORM_ADMIN suspends a business or a branch, or lifts it, with an
/// <c>Idempotency-Key</c>, a new authenticator code's grant (API-90.25) in <c>X-Step-Up-Token</c>, a reason code and a
/// note. Lifting takes <c>If-Match</c>. Nothing here is stored by a browser or proxy.
/// </summary>
public static class AdminEnforcementEndpoints
{
    private const string StepUpTokenHeader = "X-Step-Up-Token";

    private delegate Task<Result<EnforcementDto>> Change(EnforcementCommand command, CancellationToken ct);

    public static void Map(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/v1/admin").WithTags("Admin").RequireAuthorization(StaffAccess.PlatformAdminOnly)
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });
        MapChange(admin, "/businesses/{id:guid}/suspend", "SuspendBusiness", service => service.SuspendBusinessAsync);
        MapChange(admin, "/branches/{id:guid}/suspend", "SuspendBranch", service => service.SuspendBranchAsync);
        MapReinstate(admin, "/businesses/{id:guid}/reinstate", "ReinstateBusiness",
            service => service.ReinstateBusinessAsync);
        MapReinstate(admin, "/branches/{id:guid}/reinstate", "ReinstateBranch",
            service => service.ReinstateBranchAsync);
    }

    private static void MapChange(RouteGroupBuilder admin, string route, string name,
        Func<EnforcementService, Change> changeOf) =>
        Described(admin.MapPost(route, (Guid id, EnforcementRequest request, HttpContext context,
            EnforcementService service) => RunAsync(context, changeOf(service), id, request, null)), name);

    private static void MapReinstate(RouteGroupBuilder admin, string route, string name,
        Func<EnforcementService, Change> changeOf) =>
        Described(admin.MapPost(route, async (Guid id, EnforcementRequest request, HttpContext context,
                EnforcementService service) =>
                ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString()) is { } version
                    ? await RunAsync(context, changeOf(service), id, request, version)
                    : Problems.ToResult(context, EnforcementErrors.PreconditionRequired)), name)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static RouteHandlerBuilder Described(RouteHandlerBuilder endpoint, string name) =>
        endpoint.WithName(name).RequireIdempotencyKey().Produces<EnforcementDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

    private static async Task<IResult> RunAsync(HttpContext context, Change change, Guid targetId,
        EnforcementRequest request, int? version)
    {
        // The staff policy has checked a live session, so its id is in the token.
        var admin = new EnforcingAdmin(SignedInUsers.RequiredIdOf(context.User),
            SignedInUsers.SessionIdOf(context.User).GetValueOrDefault(),
            context.Request.Headers[StepUpTokenHeader].ToString());
        var result = await change(new EnforcementCommand(admin, targetId, request, version), context.RequestAborted);
        return result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);
    }
}
