using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static ItsNearby.Modules.Identity.IdentityHttp;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.7 to API-10.11: the signed-in user's own account (ID-05). Signed-in only, and every endpoint re-checks
/// that the session is still live, because the access token outlives logout by up to 15 min. Each endpoint here is
/// account management, so each opts out of the consent gate (DEC-006) on its own line; a new /v1/me endpoint (saved
/// locations, alerts) is gated unless it does the same.
/// </summary>
public static class MeEndpoints
{
    /// <summary>API-10.6: the grant from POST /v1/auth/step-up.</summary>
    public const string StepUpTokenHeader = "X-Step-Up-Token";

    public static void Map(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/v1/me").WithTags("Me");

        me.MapGet("", async (HttpContext context, MeService profiles, CancellationToken ct) =>
                Respond(context, await profiles.GetAsync(Callers.Of(context.User), ct), Results.Ok))
            .WithName("GetMe").AllowBeforeConsents()
            .Produces<MeDto>().ProducesProblem(StatusCodes.Status401Unauthorized);

        me.MapPatch("", async (UpdateMeRequest request, HttpContext context, MeService profiles,
                CancellationToken ct) =>
                Respond(context, await profiles.UpdateAsync(Callers.Of(context.User), request, ct), Results.Ok))
            .WithName("UpdateMe").AllowBeforeConsents()
            .Produces<MeDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        me.MapGet("/consents", async (HttpContext context, ConsentService consents, CancellationToken ct) =>
                Respond(context, await consents.GetAsync(Callers.Of(context.User), ct), Results.Ok))
            .WithName("GetConsents").AllowBeforeConsents()
            .Produces<ConsentsDto>().ProducesProblem(StatusCodes.Status401Unauthorized);

        me.MapPut("/consents", async (RecordConsentsRequest request, HttpContext context, ConsentService consents,
                CancellationToken ct) =>
                Respond(context, await consents.RecordAsync(Callers.Of(context.User), request, ct), Results.Ok))
            .WithName("RecordConsents").AllowBeforeConsents()
            .Produces<ConsentsDto>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        me.MapGet("/sessions", async (HttpContext context, SessionService sessions, CancellationToken ct) =>
                Respond(context, await sessions.ListAsync(Callers.Of(context.User), ct), Results.Ok))
            .WithName("ListSessions").AllowBeforeConsents().Produces<Page<SessionDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // {id} is the session family id from the list (SessionDto.Id).
        me.MapDelete("/sessions/{id:guid}", async (Guid id, HttpContext context, SessionService sessions,
                CancellationToken ct) =>
                Respond(context, await sessions.SignOutSessionFamilyAsync(Callers.Of(context.User), id, ct),
                    _ => Results.NoContent()))
            .WithName("SignOutSession").AllowBeforeConsents().Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status404NotFound);

        me.MapPost("/deletion-requests", async (DeletionRequestInput request, HttpContext context,
                DeletionRequestService requests, CancellationToken ct) =>
                Respond(context, await requests.RequestAsync(Callers.Of(context.User), request,
                    context.Request.Headers[StepUpTokenHeader].ToString(), context.CorrelationId(), ct), Accepted))
            .WithName("RequestAccountDeletionOrExport").AllowBeforeConsents().RequireIdempotencyKey()
            .Produces<DeletionRequestDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);
    }
}
