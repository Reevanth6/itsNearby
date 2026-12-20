using System.Globalization;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// ST-053 slice a2's writes (design §14): a branch's weekly hours (API-40.10), special hours (API-40.11) and live
/// status (API-40.12), and a business's operational status (API-40.15). The fallback policy requires a signed-in
/// user with current consents; the services check the branch or business (API-04.2). Every answer is the caller's
/// own, so none is stored by a browser or proxy.
/// </summary>
public static class BranchScheduleEndpoints
{
    /// <summary>Retry-After for S-6's limits: the live-status window is an hour, the business's a day.</summary>
    private static readonly TimeSpan LiveStatusWindow = TimeSpan.FromHours(1);

    private static readonly TimeSpan OperationalStatusWindow = TimeSpan.FromDays(1);

    public static void Map(IEndpointRouteBuilder app)
    {
        var provider = app.MapGroup("/v1/provider").WithTags("Provider").AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });

        provider.MapPut("/branches/{branchId:guid}/hours", SetHoursAsync).WithName("SetMyBranchHours")
            .Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        provider.MapPost("/branches/{branchId:guid}/special-hours", AddSpecialHoursAsync)
            .WithName("AddMyBranchSpecialHours").RequireIdempotencyKey()
            .Produces<ProviderSpecialHoursDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        provider.MapDelete("/branches/{branchId:guid}/special-hours/{specialHoursId:guid}", RemoveSpecialHoursAsync)
            .WithName("RemoveMyBranchSpecialHours").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        MapLiveStatus(provider);

        provider.MapPost("/businesses/{businessId:guid}/operational-status", SetOperationalStatusAsync)
            .WithName("SetMyBusinessOperationalStatus").Produces<BusinessOperationalStatusDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static void MapLiveStatus(RouteGroupBuilder provider)
    {
        provider.MapPut("/branches/{branchId:guid}/live-status", async (Guid branchId, SetLiveStatusRequest request,
                HttpContext context, LiveStatusService service) =>
                RespondLimited(context, await service.SetAsync(new LiveStatusTarget(Caller(context), branchId),
                    request, context.RequestAborted), Results.Ok, LiveStatusWindow))
            .WithName("SetMyBranchLiveStatus").Produces<LiveStatusDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        provider.MapDelete("/branches/{branchId:guid}/live-status", async (Guid branchId, HttpContext context,
                LiveStatusService service) =>
                RespondLimited(context, await service.ClearAsync(new LiveStatusTarget(Caller(context), branchId),
                    context.RequestAborted), _ => Results.NoContent(), LiveStatusWindow))
            .WithName("ClearMyBranchLiveStatus").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    // API-01.3, architect §10 q5: the weekly hours are part of the branch, at the branch version the caller read.
    private static async Task<IResult> SetHoursAsync(Guid branchId, SetBranchHoursRequest request,
        HttpContext context, BranchHoursService service, ISearchVocabularySource vocabulary)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new BranchHoursUpdate(new BranchVersionedWrite(Caller(context), branchId, version), request);
        // ST-053 §33.8 M2: the same branch as API-40.7 reads, its localities named.
        return Respond(context,
            await BranchEndpoints.Named(service.SetAsync(update, context.RequestAborted), vocabulary,
                BranchEndpoints.AfterTheWrite),
            branch => WithETag(context, branch.Version, Results.Ok(branch)));
    }

    private static async Task<IResult> AddSpecialHoursAsync(Guid branchId, AddSpecialHoursRequest request,
        HttpContext context, SpecialHoursService service) =>
        Respond(context, await service.AddAsync(new SpecialHoursTarget(Caller(context), branchId), request,
                context.RequestAborted),
            added => WithETag(context, added.Version, Results.Created(
                $"/v1/provider/branches/{branchId}/special-hours/{added.Row.Id}", added.Row)));

    private static async Task<IResult> RemoveSpecialHoursAsync(Guid branchId, Guid specialHoursId,
        HttpContext context, SpecialHoursService service) =>
        Respond(context, await service.RemoveAsync(new SpecialHoursTarget(Caller(context), branchId), specialHoursId,
            context.RequestAborted), version => WithETag(context, version, Results.NoContent()));

    // 02 §8, architect F6: If-Match on the business's version (03 shows none; recorded for ST-086).
    private static async Task<IResult> SetOperationalStatusAsync(Guid businessId,
        SetOperationalStatusRequest request, HttpContext context, OperationalStatusService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new OperationalStatusUpdate(Caller(context), businessId, version, request);
        return RespondLimited(context, await service.SetAsync(update, context.RequestAborted),
            status => WithETag(context, status.Version, Results.Ok(status)), OperationalStatusWindow);
    }

    private static int? VersionRead(HttpContext context) =>
        ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString());

    private static IResult PreconditionRequired(HttpContext context) =>
        Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
            "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired));

    private static IResult WithETag(HttpContext context, int version, IResult result)
    {
        context.Response.Headers.ETag = $"\"{version}\"";
        return result;
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);

    /// <summary>
    /// The answer of a write with a limit: a 429 also says how long the limit's window is, an upper bound on the wait
    /// (03 §4.2: Retry-After set).
    /// </summary>
    private static IResult RespondLimited<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess,
        TimeSpan window)
    {
        if (!result.IsSuccess && result.Error.Status == StatusCodes.Status429TooManyRequests)
            context.Response.Headers.RetryAfter = ((int)window.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        return Respond(context, result, onSuccess);
    }
}
