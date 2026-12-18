using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The provider offer endpoints of ST-060 slice 1 (API-50.3, API-50.4, API-50.5 and the offer GET; design §9). The
/// fallback policy requires a signed-in user with current consents; the service then checks the branch (API-04.2).
/// Drafts, SKUs and stock quantities are the business's own, so no answer is stored by a browser or proxy.
/// </summary>
public static class OfferEndpoints
{
    /// <summary>Where a create keeps the body it read for the access check, so it is read once.</summary>
    private const string BodyItem = "catalog.offer-body";

    public static void Map(IEndpointRouteBuilder app)
    {
        var provider = app.MapGroup("/v1/provider").WithTags("Catalog")
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });

        provider.MapGet("/branches/{branchId:guid}/offers", ListAsync).WithName("ListMyBranchOffers")
            .Produces<Page<ProviderOfferDto>>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        provider.MapGet("/offers/{offerId:guid}", async (Guid offerId, HttpContext context, OfferService service) =>
                Respond(context, await service.GetAsync(Caller(context), offerId, context.RequestAborted),
                    offer => WithETag(context, offer, Results.Ok(offer))))
            .WithName("GetMyOffer").Produces<ProviderOfferDto>().ProducesProblem(StatusCodes.Status404NotFound);

        // The branch is checked before the Idempotency-Key, so a stranger's create without one is 404, not 400. A
        // replay answers the stored body without ETag or Location (Idempotency; architect A-9), so a create sends
        // neither: the DTO has the version.
        provider.MapPost("/offers", CreateAsync).WithName("CreateOffer")
            .AddEndpointFilter(CheckBranchFirstAsync).RequireIdempotencyKey()
            .Produces<ProviderOfferDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        provider.MapPatch("/offers/{offerId:guid}", UpdateAsync).WithName("UpdateMyOffer")
            .Produces<ProviderOfferDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> ListAsync(Guid branchId, string? status, string? freshness, string? q,
        string? cursor, int? limit, HttpContext context, OfferService service) =>
        Respond(context, await service.ListAsync(Caller(context), branchId,
            new OfferListFilter(status, freshness, q, cursor, limit), context.RequestAborted), Results.Ok);

    private static async Task<IResult> CreateAsync(HttpContext context, OfferService service) =>
        Respond(context, await service.CreateAsync(Caller(context), (JsonElement)context.Items[BodyItem]!,
            context.RequestAborted), offer => Results.Json(offer, statusCode: StatusCodes.Status201Created));

    // API-01.3: a PATCH names the version read, as If-Match; without one it is 428, but only for one who may edit.
    private static async Task<IResult> UpdateAsync(Guid offerId, HttpContext context, OfferService service)
    {
        var patch = new OfferPatch(Caller(context), offerId, VersionOf(context.Request.Headers.IfMatch.ToString()),
            ct => OfferBodies.ReadAsync(context.Request, ct));
        return Respond(context, await service.UpdateAsync(patch, context.RequestAborted),
            offer => WithETag(context, offer, Results.Ok(offer)));
    }

    /// <summary>
    /// A create's body is read here (at most 64 KiB, S-11) and its branch checked before anything else answers:
    /// a stranger's create gets the same 404 with or without a key, with any body (S-1).
    /// </summary>
    private static async ValueTask<object?> CheckBranchFirstAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var body = await OfferBodies.ReadAsync(context.Request, context.RequestAborted);
        var branchId = body.IsSuccess ? BranchIdOf(body.Value) : null;
        if (branchId is { } id && !await context.RequestServices.GetRequiredService<OfferService>()
                .MayEditBranchAsync(Caller(context), id, context.RequestAborted))
            return Problems.ToResult(context, CatalogErrors.NotFound);
        if (!body.IsSuccess) return Problems.ToResult(context, body.Error);
        context.Items[BodyItem] = body.Value;
        return await next(invocation);
    }

    private static Guid? BranchIdOf(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty("branchId", out var value)
        && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var branchId)
            ? branchId
            : null;

    private static int? VersionOf(string ifMatch) =>
        int.TryParse(ifMatch.Trim().Trim('"'), out var version) && version > 0 ? version : null;

    private static IResult WithETag(HttpContext context, ProviderOfferDto offer, IResult result)
    {
        context.Response.Headers.ETag = $"\"{offer.Version}\"";
        return result;
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);
}
