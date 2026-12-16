using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The branch endpoints of ST-051 (API-40.6, API-40.6a, API-40.7). The fallback policy requires a signed-in user with
/// current consents; <see cref="BranchService"/> then checks the business or branch (API-04.2). The answers hold a
/// private address for those who may see it, so none is stored by a browser or proxy.
/// </summary>
public static class BranchEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var branches = app.MapGroup("/v1/provider/branches").WithTags("Provider")
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });

        branches.MapPost("", CreateAsync).WithName("CreateBranch").RequireIdempotencyKey()
            .Produces<ProviderBranchDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        branches.MapGet("/{branchId:guid}", async (Guid branchId, HttpContext context, BranchService service) =>
                Respond(context, await service.GetAsync(Caller(context), branchId, context.RequestAborted),
                    branch => WithVersion(context, branch, Results.Ok(branch))))
            .WithName("GetMyBranch").Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status404NotFound);

        branches.MapPatch("/{branchId:guid}", UpdateAsync).WithName("UpdateMyBranch")
            .Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // API-40.6a (design §14): the answer is where an owner's address is, so no browser or proxy keeps it.
        app.MapPost("/v1/provider/geo/geocode-address", async (GeocodeAddressRequest request, HttpContext context,
                AddressLookup lookup) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Respond(context, await lookup.GeocodeAsync(Caller(context), request, context.RequestAborted),
                    Results.Ok);
            })
            .WithTags("Provider").WithName("GeocodeAddress").Produces<GeocodedAddressDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> CreateAsync(CreateBranchRequest request, HttpContext context,
        BranchService service) =>
        Respond(context, await service.CreateAsync(Caller(context), request, context.RequestAborted),
            branch => WithVersion(context, branch, Results.Created($"/v1/provider/branches/{branch.Id}", branch)));

    // API-01.3: a PATCH of a versioned resource names the version read, as If-Match; without one it is 428.
    private static async Task<IResult> UpdateAsync(Guid branchId, UpdateBranchRequest request, HttpContext context,
        BranchService service)
    {
        if (ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString()) is not { } version)
            return Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
                "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired));
        var update = new BranchUpdate(Caller(context), branchId, version, request);
        return Respond(context, await service.UpdateAsync(update, context.RequestAborted),
            branch => WithVersion(context, branch, Results.Ok(branch)));
    }

    private static IResult WithVersion(HttpContext context, ProviderBranchDto branch, IResult result)
    {
        context.Response.Headers.ETag = $"\"{branch.Version}\"";
        return result;
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);
}
