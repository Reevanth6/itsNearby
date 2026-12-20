using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The provider offer endpoints of ST-060 (API-50.3 to API-50.6, API-50.8 and the offer GET; design §9). The
/// fallback policy requires a signed-in user with current consents; the service then checks the branch (API-04.2).
/// Drafts, SKUs and stock quantities are the business's own, so no answer is stored by a browser or proxy.
/// </summary>
public static class OfferEndpoints
{
    /// <summary>Where a create or a confirm keeps the body it read after the access check: it is read once.</summary>
    private const string BodyItem = "catalog.offer-body";

    /// <summary>Where a confirm keeps the branch its permission check found the offer in (S-1).</summary>
    private const string BranchItem = "catalog.offer-branch";

    /// <summary>Where a copy keeps the business its first check found both branches in (design §23.12).</summary>
    private const string CopyBusinessItem = "catalog.copy-business";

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

        // API-50.11 (design §23.12): both branches are checked before the Idempotency-Key, as a create's.
        provider.MapPost("/offers/copy", CopyAsync).WithName("CopyOffers")
            .AddEndpointFilter(CheckCopyFirstAsync).RequireIdempotencyKey()
            .Produces<OfferCopyDto>(StatusCodes.Status201Created)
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

        MapTransitions(provider);

        // API-50.6: the offer is checked before the Idempotency-Key, so a stranger's confirm without one is 404.
        provider.MapPost("/offers/{offerId:guid}/confirm", ConfirmAsync).WithName("ConfirmMyOffer")
            .AddEndpointFilter(CheckConfirmFirstAsync).RequireIdempotencyKey()
            .Produces<ProviderOfferDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    /// <summary>API-50.8: publish, pause and DELETE, each at the version read (If-Match), with no body.</summary>
    private static void MapTransitions(RouteGroupBuilder provider)
    {
        provider.MapPost("/offers/{offerId:guid}/publish",
                async (Guid offerId, HttpContext context, OfferLifecycle lifecycle) =>
                    Respond(context, await lifecycle.PublishAsync(TransitionOf(context, offerId),
                        context.RequestAborted), offer => WithETag(context, offer, Results.Ok(offer))))
            .WithName("PublishMyOffer").WithTransitionProblems();
        provider.MapPost("/offers/{offerId:guid}/pause",
                async (Guid offerId, HttpContext context, OfferLifecycle lifecycle) =>
                    Respond(context, await lifecycle.PauseAsync(TransitionOf(context, offerId),
                        context.RequestAborted), offer => WithETag(context, offer, Results.Ok(offer))))
            .WithName("PauseMyOffer").WithTransitionProblems();
        provider.MapDelete("/offers/{offerId:guid}",
                async (Guid offerId, HttpContext context, OfferLifecycle lifecycle) =>
                    Respond(context, await lifecycle.RemoveAsync(TransitionOf(context, offerId),
                        context.RequestAborted), _ => Results.NoContent()))
            .WithName("DeleteMyOffer").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static RouteHandlerBuilder WithTransitionProblems(this RouteHandlerBuilder endpoint) =>
        endpoint.Produces<ProviderOfferDto>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private static OfferTransition TransitionOf(HttpContext context, Guid offerId) =>
        new(Caller(context), offerId, VersionOf(context.Request.Headers.IfMatch.ToString()));

    internal static async Task<IResult> ConfirmAsync(Guid offerId, HttpContext context, OfferConfirmation service)
    {
        if (!TryItem<Guid>(context, BranchItem, out var branchId) || !TryItem<JsonElement>(context, BodyItem,
                out var body))
            return Problems.ToResult(context, CatalogErrors.NotFound);
        var ifMatch = context.Request.Headers.IfMatch.Count == 0
            ? IfMatch.None
            : new IfMatch(true, VersionOf(context.Request.Headers.IfMatch.ToString()));
        var confirm = new OfferConfirm(Caller(context), offerId, branchId, ifMatch, body);
        return Respond(context, await service.ConfirmAsync(confirm, context.RequestAborted),
            offer => WithETag(context, offer, Results.Ok(offer)));
    }

    /// <summary>
    /// What a filter left for the handler. Only the access filter puts it there, after its check, so a handler that
    /// finds nothing (the filter dropped or reordered) answers the same 404 as a stranger, never a 500 (architect
    /// review of slice 2).
    /// </summary>
    private static bool TryItem<T>(HttpContext context, string key, out T value)
    {
        if (context.Items.TryGetValue(key, out var item) && item is T typed)
        {
            value = typed;
            return true;
        }
        value = default!;
        return false;
    }

    /// <summary>
    /// A confirm's offer is checked first (S-1), with <c>catalog.stock.confirm</c>, then its body read (at most
    /// 64 KiB, S-11): a stranger gets the same 404 with or without a key, with any body.
    /// </summary>
    private static async ValueTask<object?> CheckConfirmFirstAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var offerId = invocation.GetArgument<Guid>(0); // ConfirmAsync's first parameter
        var branch = await context.RequestServices.GetRequiredService<OfferAccess>().BranchOfOfferAsync(
            Caller(context), offerId, ProviderPermissions.CatalogStockConfirm, context.RequestAborted);
        if (branch is null) return Problems.ToResult(context, CatalogErrors.NotFound);
        var body = await OfferBodies.ReadAsync(context.Request, context.RequestAborted);
        if (!body.IsSuccess) return Problems.ToResult(context, body.Error);
        context.Items[BodyItem] = body.Value;
        context.Items[BranchItem] = branch.BranchId;
        return await next(invocation);
    }

    private static async Task<IResult> ListAsync(Guid branchId, string? status, string? freshness, string? q,
        string? cursor, int? limit, HttpContext context, OfferService service) =>
        Respond(context, await service.ListAsync(Caller(context), branchId,
            new OfferListFilter(status, freshness, q, cursor, limit), context.RequestAborted), Results.Ok);

    internal static async Task<IResult> CreateAsync(HttpContext context, OfferService service) =>
        TryItem<JsonElement>(context, BodyItem, out var body)
            ? Respond(context, await service.CreateAsync(Caller(context), body, context.RequestAborted),
                offer => Results.Json(offer, statusCode: StatusCodes.Status201Created))
            : Problems.ToResult(context, CatalogErrors.NotFound);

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

    /// <summary>
    /// A copy's body is read here (64 KiB, S-11) and each branch id in it that is a uuid checked first: a stranger
    /// to either branch, or two branches of different businesses, get the same 404 with or without a key (S-1).
    /// </summary>
    private static async ValueTask<object?> CheckCopyFirstAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var body = await OfferBodies.ReadAsync(context.Request, context.RequestAborted);
        var access = await context.RequestServices.GetRequiredService<OfferCopier>().CheckAsync(Caller(context),
            body.IsSuccess ? OfferCopyReader.BranchIdOf(body.Value, OfferCopyReader.FromBranchId) : null,
            body.IsSuccess ? OfferCopyReader.BranchIdOf(body.Value, OfferCopyReader.ToBranchId) : null,
            context.RequestAborted);
        if (!access.IsAllowed) return Problems.ToResult(context, CatalogErrors.NotFound);
        if (!body.IsSuccess) return Problems.ToResult(context, body.Error);
        context.Items[BodyItem] = body.Value;
        if (access.BusinessId is { } businessId) context.Items[CopyBusinessItem] = businessId;
        return await next(invocation);
    }

    /// <summary>
    /// The body's shape (400), then the copy. A shape that passed names both branches, so the first check found their
    /// business; without it the filter didn't run, the same 404 as a stranger.
    /// </summary>
    internal static async Task<IResult> CopyAsync(HttpContext context, OfferCopier copier, CatalogOptions options)
    {
        if (!TryItem<JsonElement>(context, BodyItem, out var body))
            return Problems.ToResult(context, CatalogErrors.NotFound);
        var request = OfferCopyReader.Read(body, options.MaxOffersPerCopy);
        if (!request.IsSuccess) return Problems.ToResult(context, request.Error);
        if (!TryItem<Guid>(context, CopyBusinessItem, out var businessId))
            return Problems.ToResult(context, CatalogErrors.NotFound);
        return Respond(context, await copier.CopyAsync(Caller(context), request.Value, businessId,
            context.RequestAborted), copy => Results.Json(copy, statusCode: StatusCodes.Status201Created));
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
