using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The branch endpoints of ST-051 (API-40.6, API-40.6a, API-40.7, API-40.8, API-40.9, API-40.13, API-40.14) and
/// ST-053's public preview. The fallback policy requires a signed-in user with current consents; the services then
/// check the business or branch (API-04.2). The answers hold a private address for those who may see it, so none is
/// stored by a browser or proxy.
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

        // ST-053 design §14, security review ST-053 S-4: what customers would see, draft or published.
        branches.MapGet("/{branchId:guid}/public-preview", async (Guid branchId, string? lang, HttpContext context,
                BranchPreviewService preview) =>
                Respond(context, await preview.PreviewAsync(Caller(context), branchId, ProfileEndpoints.Locale(lang),
                    context.RequestAborted), Results.Ok))
            .WithName("PreviewMyBranch").Produces<PublicBranchDto>().ProducesProblem(StatusCodes.Status404NotFound);

        branches.MapPatch("/{branchId:guid}", UpdateAsync).WithName("UpdateMyBranch")
            .Produces<ProviderBranchDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        branches.MapPut("/{branchId:guid}/service-areas", SetServiceAreasAsync).WithName("SetMyBranchServiceAreas")
            .Produces<BranchServiceAreasDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPut("/{branchId:guid}/contacts", SetContactsAsync).WithName("SetMyBranchContacts")
            .Produces<BranchContactsDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        MapPublication(branches);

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
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new BranchUpdate(Caller(context), branchId, version, request);
        return Respond(context, await service.UpdateAsync(update, context.RequestAborted),
            branch => WithVersion(context, branch, Results.Ok(branch)));
    }

    // API-40.8, design §15.1: the whole set, at the branch version the caller read.
    private static async Task<IResult> SetServiceAreasAsync(Guid branchId, SetServiceAreasRequest request,
        HttpContext context, ServiceAreaService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new ServiceAreaUpdate(new BranchVersionedWrite(Caller(context), branchId, version), request);
        return Respond(context, await service.SetAsync(update, context.RequestAborted),
            areas => WithETag(context, areas.Version, Results.Ok(areas)));
    }

    // API-40.9, design §15.1, §15.3.
    private static async Task<IResult> SetContactsAsync(Guid branchId, SetContactsRequest request, HttpContext context,
        BranchContactService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var update = new ContactUpdate(new BranchVersionedWrite(Caller(context), branchId, version), request);
        return Respond(context, await service.SetAsync(update, context.RequestAborted),
            contacts => WithETag(context, contacts.Version, Results.Ok(contacts)));
    }

    /// <summary>
    /// API-40.13, API-40.14 (design §16.2): each at the version the caller read. 03 §4 marks only publish Idem: a
    /// retried unpublish or archive gets 412 or 404, and the client reads the branch again.
    /// </summary>
    private static void MapPublication(RouteGroupBuilder branches)
    {
        branches.MapPost("/{branchId:guid}/publish", PublishAsync).WithName("PublishMyBranch").RequireIdempotencyKey()
            .Produces<BranchPublicationDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPost("/{branchId:guid}/unpublish", UnpublishAsync).WithName("UnpublishMyBranch")
            .Produces<BranchPublicationDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        branches.MapPost("/{branchId:guid}/archive", ArchiveAsync).WithName("ArchiveMyBranch")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static async Task<IResult> PublishAsync(Guid branchId, HttpContext context,
        BranchPublicationService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var write = new BranchVersionedWrite(Caller(context), branchId, version);
        return Respond(context, await service.PublishAsync(write, context.RequestAborted), Published(context));
    }

    private static async Task<IResult> UnpublishAsync(Guid branchId, BranchReasonRequest request,
        HttpContext context, BranchPublicationService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var change = new BranchStatusChange(new BranchVersionedWrite(Caller(context), branchId, version),
            request.Reason);
        return Respond(context, await service.UnpublishAsync(change, context.RequestAborted), Published(context));
    }

    private static async Task<IResult> ArchiveAsync(Guid branchId, BranchReasonRequest request, HttpContext context,
        BranchPublicationService service)
    {
        if (VersionRead(context) is not { } version) return PreconditionRequired(context);
        var change = new BranchStatusChange(new BranchVersionedWrite(Caller(context), branchId, version),
            request.Reason);
        return Respond(context, await service.ArchiveAsync(change, context.RequestAborted),
            _ => Results.NoContent());
    }

    private static Func<BranchPublicationDto, IResult> Published(HttpContext context) =>
        answer => WithVersion(context, answer.Branch, Results.Ok(answer));

    private static int? VersionRead(HttpContext context) =>
        ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString());

    private static IResult PreconditionRequired(HttpContext context) =>
        Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
            "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired));

    private static IResult WithVersion(HttpContext context, ProviderBranchDto branch, IResult result) =>
        WithETag(context, branch.Version, result);

    private static IResult WithETag(HttpContext context, int version, IResult result)
    {
        context.Response.Headers.ETag = $"\"{version}\"";
        return result;
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);
}
