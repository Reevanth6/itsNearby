using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// "Report wrong info" (ST-071 design §4; API-70.7, API-70.9, API-70.10, API-90.8). Nothing here is stored by a browser
/// or a proxy, and no body is logged.
/// </summary>
public static class ReportEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // Open to guests, and the same for everyone: a token that comes with it is read by nothing, its user id not
        // even by the logs, so a report can't be tied to an account (design §3).
        app.MapPost("/v1/reports", TakeAsync).WithTags("Reports").WithName("ReportWrongInfo").AllowAnonymous()
            .WithoutUserLogScope().AddEndpointFilter(NoStoreAsync)
            .Produces<ReportReceipt>(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status429TooManyRequests);
        MapShop(app.MapGroup("/v1/provider/reports").WithTags("Provider").RequireAuthorization()
            .AddEndpointFilter(NoStoreAsync));
        MapStaff(app.MapGroup("/v1/admin/reports").WithTags("Admin")
            .RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin).AddEndpointFilter(NoStoreAsync));
    }

    private static async Task<IResult> TakeAsync(ReportRequest request, HttpContext context, ReportIntake intake,
        GuestKeys guestKeys, CancellationToken ct)
    {
        var valid = ReportValidation.Check(request);
        if (!valid.IsSuccess) return Problems.ToResult(context, valid.Error);
        var (device, network) = guestKeys.ReportKeysOf(context);
        var taken = await intake.TakeAsync(valid.Value, new ReportCaller(device, network), ct);
        if (taken.Error is null)
            return Results.Json(new ReportReceipt(taken.IsShopAsked), statusCode: StatusCodes.Status202Accepted);
        // At least a second, so that no client retries in a tight loop.
        if (taken.RetryAfter is { } wait)
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString();
        return Problems.ToResult(context, taken.Error);
    }

    private static void MapShop(RouteGroupBuilder reports)
    {
        reports.MapGet("", async (Guid businessId, HttpContext context, ShopReports shop) =>
                Results.Ok(new ShopReportList(
                    await shop.ListAsync(Caller(context), businessId, context.RequestAborted))))
            .WithName("ListShopReports").Produces<ShopReportList>();
        reports.MapPost("/{id:guid}/response", (Guid id, ShopAnswerRequest request, HttpContext context,
                ShopReports shop) => WithVersionAsync(context, async version =>
                await shop.AnswerAsync(Caller(context), id, version, request, context.RequestAborted) is { } problem
                    ? Problems.ToResult(context, problem)
                    : Results.NoContent()))
            .WithName("AnswerShopReport").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static void MapStaff(RouteGroupBuilder reports)
    {
        reports.MapGet("", async ([AsParameters] ReportQuery query, HttpContext context, StaffReports staff) =>
                Respond(context, await staff.ListAsync(Caller(context), query, context.RequestAborted)))
            .WithName("ListReports").Produces<Page<ReportSummaryDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);
        reports.MapGet("/counts", async (HttpContext context, StaffReports staff) =>
                Results.Ok(await staff.CountAsync(Caller(context), context.RequestAborted)))
            .WithName("CountReports").Produces<ReportCountsDto>();
        reports.MapGet("/{id:guid}", async (Guid id, HttpContext context, StaffReports staff) =>
                Respond(context, await staff.GetAsync(Caller(context), id, context.RequestAborted)))
            .WithName("GetReport").Produces<ReportCaseDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        WithRefusals(reports.MapPost("/{id:guid}/decision", (Guid id, ReportDecisionRequest request,
                HttpContext context, StaffReportActions actions) => WithVersionAsync(context, async version =>
                Respond(context, await actions.DecideAsync(Caller(context), id, version, request,
                    context.RequestAborted))))
            .WithName("DecideReport"));
        WithRefusals(reports.MapPost("/{id:guid}/ask-shop", (Guid id, HttpContext context,
                StaffReportActions actions) => WithVersionAsync(context, async version =>
                Respond(context, await actions.AskShopAsync(Caller(context), id, version, context.RequestAborted))))
            .WithName("AskShopAboutReport"));
    }

    private static void WithRefusals(RouteHandlerBuilder action) =>
        action.Produces<ReportCaseDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async ValueTask<object?> NoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }

    private static async Task<IResult> WithVersionAsync(HttpContext context, Func<int, Task<IResult>> action) =>
        int.TryParse(context.Request.Headers.IfMatch.ToString().Trim().Trim('"'), out var version) && version > 0
            ? await action(version)
            : Problems.ToResult(context, ReportErrors.PreconditionRequired);

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);
}
