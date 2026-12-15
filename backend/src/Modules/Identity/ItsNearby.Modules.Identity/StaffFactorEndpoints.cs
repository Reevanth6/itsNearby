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
    /// <summary>Staff role, live session and consents, without the factor: only these three endpoints use it.</summary>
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
    }
}
