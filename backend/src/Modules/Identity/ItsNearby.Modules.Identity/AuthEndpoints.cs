using System.Security.Claims;
using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Identity;

/// <summary>API-10.1 to API-10.5 (03 §4, ID-02). Guest endpoints except logout.</summary>
public static class AuthEndpoints
{
    public const string DeviceIdHeader = "X-Device-Id";
    private const int MaxUserAgentLength = 256;

    public static void Map(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/v1/auth").WithTags("Auth");

        auth.MapPost("/otp/challenges", async (ChallengeRequest request, HttpContext context,
                OtpChallengeService challenges, CancellationToken ct) =>
            Respond(context, await challenges.CreateAsync(request, OriginOf(context), ct), Accepted))
            .WithName("CreateOtpChallenge").AllowAnonymous()
            .Produces<ChallengeCreated>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        auth.MapPost("/otp/challenges/{challengeId:guid}/resend", async (Guid challengeId, HttpContext context,
                OtpChallengeService challenges, CancellationToken ct) =>
            Respond(context, await challenges.ResendAsync(challengeId, LocaleOf(context), ct), Accepted))
            .WithName("ResendOtpChallenge").AllowAnonymous()
            .Produces<ChallengeResent>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        auth.MapPost("/otp/verify", async (VerifyRequest request, HttpContext context, OtpVerifier verifier,
                CancellationToken ct) =>
            Respond(context, await verifier.VerifyAsync(request, OriginOf(context), ct), Results.Ok))
            .WithName("VerifyOtp").AllowAnonymous().RequireRateLimiting(IdentityModule.OtpVerifyRateLimitPolicy)
            .Produces<SignedIn>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/token/refresh", async (RefreshRequest request, HttpContext context, SessionService sessions,
                CancellationToken ct) =>
            Respond(context, await sessions.RefreshAsync(request.RefreshToken, ct), Results.Ok))
            .WithName("RefreshToken").AllowAnonymous()
            .Produces<SignedIn>().ProducesProblem(StatusCodes.Status401Unauthorized);

        // Signed-in only: the fallback policy requires an authenticated user (IdentityModule). The body
        // { allDevices? } is optional, so it is read by hand: a bound body parameter would make routing reject
        // body-less requests before they reach this endpoint.
        auth.MapPost("/logout", async (HttpContext context, SessionService sessions, CancellationToken ct) =>
            {
                if (SignedInOf(context.User) is not { } caller)
                    return Problems.ToResult(context, IdentityErrors.SessionInvalid);
                var body = await ReadOptionalBodyAsync<LogoutRequest>(context, ct);
                if (!body.IsSuccess) return Problems.ToResult(context, body.Error);
                await sessions.LogoutAsync(caller.UserId, caller.SessionId, body.Value.AllDevices ?? false, ct);
                return Results.NoContent();
            })
            .WithName("Logout").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // API-10.6 (signed-in only). Code checks are limited per IP like sign-in (03 §4.3).
        auth.MapPost("/step-up", async (StepUpRequest request, HttpContext context, StepUpService stepUp,
                CancellationToken ct) =>
                SignedInOf(context.User) is { } caller
                    ? Respond(context, await stepUp.GrantAsync(caller, request, ct), Results.Ok)
                    : Problems.ToResult(context, IdentityErrors.SessionInvalid))
            .WithName("StepUp").RequireRateLimiting(IdentityModule.OtpVerifyRateLimitPolicy)
            .Produces<StepUpGranted>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    /// <summary>An optional JSON body: absent means defaults; malformed JSON is 400, not a 500.</summary>
    private static async Task<Outcome<T>> ReadOptionalBodyAsync<T>(HttpContext context, CancellationToken ct)
        where T : new()
    {
        if (!context.Request.HasJsonContentType()) return Outcome<T>.Ok(new T());
        try
        {
            return Outcome<T>.Ok(await context.Request.ReadFromJsonAsync<T>(ct) ?? new T());
        }
        catch (System.Text.Json.JsonException)
        {
            return Outcome<T>.Fail(IdentityErrors.Validation("The request body is not valid JSON."));
        }
    }

    /// <summary>Our access tokens always carry both claims; a token without them is treated as signed out.</summary>
    private static SignedInSession? SignedInOf(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst(IdentityClaims.UserId)?.Value, out var userId)
        && Guid.TryParse(user.FindFirst(IdentityClaims.SessionId)?.Value, out var sessionId)
            ? new SignedInSession(userId, sessionId)
            : null;

    private static IResult Accepted<T>(T body) => Results.Json(body, statusCode: StatusCodes.Status202Accepted);

    private static IResult Respond<T>(HttpContext context, Outcome<T> outcome, Func<T, IResult> onSuccess)
    {
        if (outcome.IsSuccess) return onSuccess(outcome.Value);
        if (outcome.RetryAfterSeconds is { } retryAfterSeconds)
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        return Problems.ToResult(context, outcome.Error);
    }

    private static RequestOrigin OriginOf(HttpContext context) => new(
        context.Connection.RemoteIpAddress?.ToString(),
        Truncate(context.Request.Headers[DeviceIdHeader].ToString(), OtpVerifier.MaxDeviceIdLength),
        Truncate(context.Request.Headers.UserAgent.ToString(), MaxUserAgentLength),
        context.CorrelationId())
    {
        SignedIn = SignedInOf(context.User)
    };

    private static string? Truncate(string value, int maxLength) =>
        value.Length == 0 ? null : value[..Math.Min(value.Length, maxLength)];

    private static string LocaleOf(HttpContext context) =>
        context.Request.Headers.AcceptLanguage.ToString().StartsWith("kn", StringComparison.OrdinalIgnoreCase)
            ? "kn" : "en";
}
