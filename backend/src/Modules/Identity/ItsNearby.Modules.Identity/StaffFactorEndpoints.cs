using ItsNearby.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static ItsNearby.Modules.Identity.IdentityHttp;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-90.22 to API-90.24 (design ST-091 §4): the staff second factor. Staff role and a live session, but not yet a
/// verified factor (<see cref="StaffFactorEndpoints.EnrolmentPolicy"/>, kept inside Identity so no other admin
/// endpoint can use it). Answers are never stored by a browser or proxy: the enrolment carries the seed (S-3).
/// </summary>
public static class StaffFactorEndpoints
{
    /// <summary>Staff role, live session and consents, without the factor: only the three endpoints of the group use it.</summary>
    internal const string EnrolmentPolicy = "staff-factor-enrolment";

    public static void Map(IEndpointRouteBuilder app)
    {
        var totp = app.MapGroup("/v1/admin/auth/totp").WithTags("Admin").RequireAuthorization(EnrolmentPolicy)
            .AddEndpointFilter(async (invocation, next) =>
            {
                invocation.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(invocation);
            });

        totp.MapPost("/enrolment", async (EnrolStaffFactorRequest request, HttpContext context,
                StaffFactorService factors, CancellationToken ct) =>
                Respond(context, await factors.EnrolAsync(Callers.Of(context.User), request,
                        context.Request.Headers[MeEndpoints.StepUpTokenHeader].ToString(), ct),
                    enrolment => Results.Json(enrolment, statusCode: StatusCodes.Status201Created)))
            .WithName("EnrolStaffFactor").Produces<StaffFactorEnrolmentDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status409Conflict);

        totp.MapPost("/enrolment/confirm", async (StaffFactorCodeRequest request, HttpContext context,
                StaffFactorService factors, CancellationToken ct) =>
                Respond(context, await factors.ConfirmAsync(Callers.Of(context.User), request, ct),
                    _ => Results.NoContent()))
            .WithName("ConfirmStaffFactor").RequireRateLimiting(IdentityModule.OtpVerifyRateLimitPolicy)
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status429TooManyRequests);

        totp.MapPost("/verify", async (StaffFactorCodeRequest request, HttpContext context,
                StaffFactorService factors, CancellationToken ct) =>
                Respond(context, await factors.VerifyAsync(Callers.Of(context.User), request, ct),
                    _ => Results.NoContent()))
            .WithName("VerifyStaffFactor").RequireRateLimiting(IdentityModule.OtpVerifyRateLimitPolicy)
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status429TooManyRequests);

        // Admins only, on a verified session, so outside the group above (ST-081 design §2).
        app.MapPost("/v1/admin/auth/totp/step-up", async (StaffFactorCodeRequest request, HttpContext context,
                StaffFactorService factors, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Respond(context, await factors.StepUpAsync(Callers.Of(context.User), request, ct), Results.Ok);
            })
            .WithTags("Admin").RequireAuthorization(StaffAccess.PlatformAdminOnly)
            .WithName("StepUpWithStaffFactor").RequireRateLimiting(IdentityModule.OtpVerifyRateLimitPolicy)
            .Produces<StepUpGranted>().ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
