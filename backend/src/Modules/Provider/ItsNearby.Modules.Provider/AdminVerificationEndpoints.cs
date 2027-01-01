using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The staff verification queue of ST-052 slice 1 (API-90.1–90.3, AD-01..03, the evidence viewer of design §5).
/// Every route needs <see cref="StaffAccess.ModeratorOrPlatformAdmin"/>: a live staff role and, since ST-091, a
/// session verified with the staff factor. Nothing here is stored by a browser or proxy.
/// </summary>
public static class AdminVerificationEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var verification = app.MapGroup("/v1/admin/verification").WithTags("Admin")
            .RequireAuthorization(StaffAccess.ModeratorOrPlatformAdmin).AddEndpointFilter(AddNoStoreAsync);

        verification.MapGet("/cases", async ([AsParameters] CaseQuery query, HttpContext context,
                VerificationQueue queue) =>
                Respond(context, await queue.ListAsync(Caller(context), query, context.RequestAborted)))
            .WithName("ListVerificationCases").Produces<Page<CaseSummaryDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        verification.MapGet("/summary", async (HttpContext context, VerificationQueue queue) =>
                Results.Ok(await queue.SummaryAsync(context.RequestAborted)))
            .WithName("GetVerificationSummary").Produces<QueueSummaryDto>();

        verification.MapGet("/cases/{caseId:guid}", async (Guid caseId, HttpContext context,
                VerificationCaseReader cases) =>
                Respond(context, await cases.GetAsync(Caller(context), caseId, context.RequestAborted)))
            .WithName("GetVerificationCase").Produces<CaseDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        verification.MapPost("/{caseId:guid}/assign", async (Guid caseId, AssignCaseRequest request,
                HttpContext context, VerificationQueue queue) =>
                Respond(context, await queue.AssignAsync(Caller(context), caseId, request, context.RequestAborted)))
            .WithName("AssignVerificationCase").Produces<CaseSummaryDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        verification.MapPost("/{caseId:guid}/decision", DecideAsync).WithName("DecideVerificationCase")
            .RequireIdempotencyKey().Produces<CaseDto>().ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        MapCaseActions(verification);
        MapEvidence(verification);
    }

    /// <summary>AD-03's Escalate (API-90.4a) and Link to existing listing (API-90.4b), DEC-045.</summary>
    private static void MapCaseActions(RouteGroupBuilder verification)
    {
        verification.MapPost("/{caseId:guid}/escalate", async (Guid caseId, EscalateCaseRequest request,
                HttpContext context, CaseEscalation escalation) =>
                VersionOf(context) is not { } version
                    ? PreconditionRequired(context)
                    : Respond(context, await escalation.EscalateAsync(StaffCallerOf(context), caseId, version, request,
                        context.RequestAborted)))
            .WithName("EscalateVerificationCase").RequireIdempotencyKey().Produces<CaseDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);

        verification.MapPost("/{caseId:guid}/link", async (Guid caseId, LinkClaimRequest request,
                HttpContext context, ClaimLinking linking) =>
                VersionOf(context) is not { } version
                    ? PreconditionRequired(context)
                    : Respond(context, await linking.LinkAsync(StaffCallerOf(context), caseId, version, request,
                        context.RequestAborted)))
            .WithName("LinkVerificationClaim").RequireIdempotencyKey().Produces<CaseDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
    }

    private static int? VersionOf(HttpContext context) =>
        ProviderEndpoints.VersionOf(context.Request.Headers.IfMatch.ToString());

    private static IResult PreconditionRequired(HttpContext context) =>
        Problems.ToResult(context, new Error(ErrorCodes.PreconditionRequired,
            "Send If-Match with the claim version you read.", StatusCodes.Status428PreconditionRequired));

    /// <summary>API-90.4: If-Match names the claim version the decider read (API-01.3), else 428.</summary>
    private static async Task<IResult> DecideAsync(Guid caseId, DecisionRequest request, HttpContext context,
        VerificationDecider decider)
    {
        if (VersionOf(context) is not { } version) return PreconditionRequired(context);
        return Respond(context,
            await decider.DecideAsync(StaffCallerOf(context), caseId, version, request, context.RequestAborted));
    }

    private static void MapEvidence(RouteGroupBuilder verification)
    {
        verification.MapPost("/cases/{caseId:guid}/evidence/{evidenceId:guid}/view", async (Guid caseId,
                Guid evidenceId, ViewEvidenceRequest request, HttpContext context, EvidenceViewer viewer) =>
                Respond(context, await viewer.ViewAsync(StaffCallerOf(context), new EvidenceRef(caseId, evidenceId),
                    request, context.RequestAborted)))
            .WithName("ViewClaimEvidence").Produces<EvidenceViewDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status410Gone).ProducesProblem(StatusCodes.Status429TooManyRequests);

        verification.MapGet("/cases/{caseId:guid}/evidence/{evidenceId:guid}/content", OpenEvidenceAsync)
            .WithName("OpenClaimEvidence").ProducesProblem(StatusCodes.Status404NotFound);

        // API-90.2b (BUG-106, DEC-128). No If-Match: whatever else changed on the claim, the file must go.
        verification.MapPost("/cases/{caseId:guid}/evidence/{evidenceId:guid}/delete", async (Guid caseId,
                Guid evidenceId, DeleteEvidenceRequest request, HttpContext context, StaffEvidenceDeletion deletion) =>
                Respond(context, await deletion.DeleteAsync(StaffCallerOf(context),
                    new EvidenceRef(caseId, evidenceId), request, context.RequestAborted)))
            .WithName("DeleteClaimEvidence").RequireIdempotencyKey().Produces<CaseDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status410Gone);
    }

    /// <summary>
    /// Streams the file for a view (security S-1): inline, never sniffed, and sandboxed, so a PDF or an image
    /// can't run script in the admin console's origin.
    /// </summary>
    private static async Task<IResult> OpenEvidenceAsync(Guid caseId, Guid evidenceId, Guid view,
        HttpContext context, EvidenceViewer viewer)
    {
        var opened = await viewer.OpenAsync(StaffCallerOf(context), new EvidenceRef(caseId, evidenceId), view,
            context.RequestAborted);
        if (!opened.IsSuccess) return Problems.ToResult(context, opened.Error);
        var file = opened.Value;
        context.Response.RegisterForDisposeAsync(file);
        context.Response.Headers.ContentDisposition = "inline";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src 'self'";
        return Results.Stream(file.Content, file.MimeType);
    }

    private static Guid Caller(HttpContext context) => SignedInUsers.RequiredIdOf(context.User);

    /// <summary>The staff policy requires a live session, so the token has one.</summary>
    private static StaffCaller StaffCallerOf(HttpContext context) =>
        new(Caller(context), SignedInUsers.RequiredSessionIdOf(context.User));

    private static IResult Respond<T>(HttpContext context, Result<T> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : Problems.ToResult(context, result.Error);

    private static async ValueTask<object?> AddNoStoreAsync(EndpointFilterInvocationContext invocation,
        EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(invocation);
    }
}
