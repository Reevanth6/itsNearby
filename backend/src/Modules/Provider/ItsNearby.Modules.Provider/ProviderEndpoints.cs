using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The signed-in provider endpoints of ST-050 (API-40.1–40.4, 40.18 to 40.21b). The fallback
/// policy requires a signed-in user with current consents; each handler then checks the specific business or claim
/// (API-04.2). Every answer holds the caller's own data, so none is stored by a browser or proxy.
/// </summary>
public static class ProviderEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var provider = app.MapGroup("/v1/provider").WithTags("Provider").AddEndpointFilter(AddNoStoreAsync);
        MapBusinesses(provider);
        MapClaims(provider);
        MapClaimEvidence(provider);
        MapClaimFollowUps(provider);
        MapClaimListingDrafts(provider);
    }

    private static void MapBusinesses(RouteGroupBuilder provider)
    {
        provider.MapGet("/businesses", async (HttpContext context, BusinessProfileService profiles) =>
                Results.Ok(new { items = await profiles.ListAsync(Caller(context), context.RequestAborted) }))
            .WithName("ListMyBusinesses");

        provider.MapPost("/businesses/duplicate-check", CheckDuplicatesAsync).WithName("CheckDuplicateBusinesses")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status429TooManyRequests);

        provider.MapPost("/businesses", CreateBusinessAsync).WithName("CreateBusiness").RequireIdempotencyKey()
            .Produces<BusinessDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        provider.MapGet("/businesses/{businessId:guid}", async (Guid businessId, HttpContext context,
                BusinessProfileService profiles) =>
                Respond(context, await profiles.GetAsync(Caller(context), businessId, context.RequestAborted),
                    WithVersion(context)))
            .WithName("GetMyBusiness").Produces<ProviderBusinessDto>().ProducesProblem(StatusCodes.Status404NotFound);

        // API-40.6b (ST-053 design §14, DEC-054 item 9): the branches the caller may see, for the dashboard.
        provider.MapGet("/businesses/{businessId:guid}/branches", async (Guid businessId, string? lang,
                HttpContext context, BranchListService branches) =>
                Respond(context, await branches.ListAsync(Caller(context), businessId, ProfileEndpoints.Locale(lang),
                    context.RequestAborted), Results.Ok))
            .WithName("ListMyBusinessBranches").Produces<ProviderBranchListDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        provider.MapPatch("/businesses/{businessId:guid}", UpdateBusinessAsync).WithName("UpdateMyBusiness")
            .Produces<ProviderBusinessDto>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static void MapClaims(RouteGroupBuilder provider)
    {
        provider.MapPost("/claims", async (CreateClaimRequest request, HttpContext context, ClaimService claims) =>
                Respond(context, await claims.CreateAsync(Caller(context), request, context.RequestAborted),
                    claim => Results.Created($"/v1/provider/claims/{claim.Id}", claim)))
            .WithName("CreateClaim").RequireIdempotencyKey().Produces<ClaimDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        provider.MapGet("/claims", async (string? cursor, int? limit, HttpContext context, ClaimService claims) =>
                Respond(context, await claims.ListAsync(Caller(context), cursor, limit, context.RequestAborted),
                    Results.Ok))
            .WithName("ListMyClaims").Produces<Page<ClaimSummaryDto>>();

        provider.MapGet("/claims/{claimId:guid}", async (Guid claimId, HttpContext context, ClaimService claims) =>
                Respond(context, await claims.GetAsync(Caller(context), claimId, context.RequestAborted), Results.Ok))
            .WithName("GetMyClaim").Produces<ClaimDto>().ProducesProblem(StatusCodes.Status404NotFound);

        provider.MapPost("/claims/{claimId:guid}/withdraw", async (Guid claimId, HttpContext context,
                ClaimService claims) =>
                Respond(context, await claims.WithdrawAsync(Caller(context), claimId, context.RequestAborted),
                    Results.Ok))
            .WithName("WithdrawClaim").RequireIdempotencyKey().Produces<ClaimDto>()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapClaimEvidence(RouteGroupBuilder provider)
    {
        provider.MapPost("/claims/{claimId:guid}/evidence", async (Guid claimId, AttachEvidenceRequest request,
                HttpContext context, ClaimEvidenceService evidence) =>
                Respond(context, await evidence.AttachAsync(Caller(context), claimId, request, context.RequestAborted),
                    attached => Results.Created($"/v1/provider/claims/{claimId}", attached)))
            .WithName("AttachClaimEvidence").Produces<ClaimEvidenceDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        // ST-053 §28.1 A9: a DELETE is idempotent by its nature; a repeat after success is 404.
        provider.MapDelete("/claims/{claimId:guid}/evidence/{evidenceId:guid}", async (Guid claimId, Guid evidenceId,
                HttpContext context, ClaimEvidenceRemoval removal) =>
                Respond(context, await removal.RemoveAsync(Caller(context), claimId, evidenceId,
                    context.RequestAborted), _ => Results.NoContent()))
            .WithName("RemoveClaimEvidence").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        provider.MapPost("/claims/{claimId:guid}/submit", async (Guid claimId, HttpContext context,
                ClaimEvidenceService evidence) =>
                Respond(context, await evidence.SubmitAsync(Caller(context), claimId, context.CorrelationId(),
                    context.RequestAborted), Results.Ok))
            .WithName("SubmitClaim").RequireIdempotencyKey().Produces<ClaimDto>()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapClaimFollowUps(RouteGroupBuilder provider)
    {
        provider.MapPost("/claims/{claimId:guid}/respond", async (Guid claimId, RespondToClaimRequest request,
                HttpContext context, ClaimFollowUpService followUps) =>
                Respond(context, await followUps.RespondAsync(Caller(context), claimId, request,
                    context.RequestAborted), Results.Ok))
            .WithName("RespondToClaim").Produces<ClaimDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        provider.MapPost("/claims/{claimId:guid}/appeals", async (Guid claimId, AppealClaimRequest request,
                HttpContext context, ClaimFollowUpService followUps) =>
                Respond(context, await followUps.AppealAsync(Caller(context), claimId, request,
                    context.RequestAborted), claim => Results.Created($"/v1/provider/claims/{claimId}", claim)))
            .WithName("AppealClaim").RequireIdempotencyKey().Produces<ClaimDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    /// <summary>API-40.21b (ST-119 design §4.3): the claimant's private draft of the listing they claim.</summary>
    private static void MapClaimListingDrafts(RouteGroupBuilder provider)
    {
        provider.MapPut("/claims/{claimId:guid}/listing-draft", async (Guid claimId, KeepListingDraftRequest request,
                HttpContext context, ClaimListingDraftService drafts) =>
                Respond(context, await drafts.KeepAsync(new ClaimantsClaim(Caller(context), claimId),
                    VersionOf(context.Request.Headers.IfMatch.ToString()), request, context.RequestAborted),
                    Results.Ok))
            .WithName("KeepClaimListingDraft").Produces<ListingDraftDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        provider.MapDelete("/claims/{claimId:guid}/listing-draft", async (Guid claimId, HttpContext context,
                ClaimListingDraftService drafts) =>
                Respond(context, await drafts.DeleteAsync(new ClaimantsClaim(Caller(context), claimId),
                    context.RequestAborted), _ => Results.NoContent()))
            .WithName("DeleteClaimListingDraft").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // The limit is per user and only this check's, so it is taken here.
    private static async Task<IResult> CheckDuplicatesAsync(DuplicateCheckRequest request, HttpContext context,
        BusinessDraftService drafts, DuplicateCheckLimiter limiter)
    {
        var caller = Caller(context);
        using var lease = limiter.Acquire(caller);
        if (!lease.IsAcquired) return Problems.ToResult(context, TooManyChecks);
        return Respond(context, await drafts.CheckDuplicatesAsync(caller, request, context.RequestAborted),
            candidates => Results.Ok(new { candidates }));
    }

    private static readonly Error TooManyChecks = new(ErrorCodes.RateLimited,
        "Too many duplicate checks. Try again later.", StatusCodes.Status429TooManyRequests);

    private static async Task<IResult> CreateBusinessAsync(CreateBusinessRequest request, HttpContext context,
        BusinessDraftService drafts, DuplicateCheckLimiter limiter)
    {
        // Security ST-053 S-40: over the limit, a lookup would still tell by 429 or 201 whether a name matches, so
        // a create that may list candidates is refused before it looks.
        if (!request.AcknowledgeDuplicates && !limiter.HasPermitLeft(Caller(context)))
            return Problems.ToResult(context, TooManyChecks);
        var outcome = await drafts.CreateAsync(Caller(context), request, context.CorrelationId(),
            context.RequestAborted);
        if (outcome.Error is { } error) return Problems.ToResult(context, error);
        if (outcome.Duplicates is not { } candidates) return Created(context, outcome.Created!);
        // Security ST-053 S-30: candidates take a lease of the check's limit, as the check does; a request that took
        // the last permit after the probe above leaves none, and this answers 429.
        using var lease = limiter.Acquire(Caller(context));
        if (!lease.IsAcquired) return Problems.ToResult(context, TooManyChecks);
        return Results.Json(new
        {
            type = $"https://errors.itsnearby.app/{ProviderErrors.DuplicateBusinessSuspected}",
            title = "duplicate business suspected",
            status = StatusCodes.Status409Conflict,
            code = ProviderErrors.DuplicateBusinessSuspected,
            detail = "This business may already exist. Claim it, or send acknowledgeDuplicates: true.",
            correlationId = context.CorrelationId(),
            candidates
        }, statusCode: StatusCodes.Status409Conflict, contentType: "application/problem+json");
    }

    private static IResult Created(HttpContext context, BusinessDto created)
    {
        context.Response.Headers.ETag = ETagOf(created.Version);
        return Results.Created($"/v1/provider/businesses/{created.Id}", created);
    }

    // API-01.3: a PATCH of a versioned resource names the version read, as If-Match; without one it is 428.
    private static async Task<IResult> UpdateBusinessAsync(Guid businessId, UpdateBusinessRequest request,
        HttpContext context, BusinessProfileService profiles)
    {
        if (VersionOf(context.Request.Headers.IfMatch.ToString()) is not { } version)
            return Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
                "Send If-Match with the version you read.", StatusCodes.Status428PreconditionRequired));
        var update = new BusinessProfileUpdate(Caller(context), businessId, version, request);
        return Respond(context, await profiles.UpdateAsync(update, context.RequestAborted), WithVersion(context));
    }

    private static Func<ProviderBusinessDto, IResult> WithVersion(HttpContext context) => business =>
    {
        context.Response.Headers.ETag = ETagOf(business.Version);
        return Results.Ok(business);
    };

    private static string ETagOf(int version) => $"\"{version}\"";

    internal static int? VersionOf(string ifMatch) =>
        int.TryParse(ifMatch.Trim().Trim('"'), out var version) && version > 0 ? version : null;

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    private static IResult Respond<T>(HttpContext context, Result<T> result, Func<T, IResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Problems.ToResult(context, result.Error);

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
