using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.IdentityModel.JsonWebTokens;

namespace ItsNearby.Modules.Identity;

/// <summary>API-10.1 to API-10.5 (03 §4, ID-02). Guest endpoints except logout.</summary>
public static class AuthEndpoints
{
    public const string DeviceIdHeader = "X-Device-Id";
    private const int MaxDeviceIdLength = 128;
    private const int MaxUserAgentLength = 256;

    public static void Map(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/v1/auth").WithTags("Auth");

        // API-10.1
        auth.MapPost("/otp/challenges", async (ChallengeRequest request, HttpContext context,
            OtpChallengeService challenges, CancellationToken ct) =>
        {
            var outcome = await challenges.CreateAsync(request, OriginOf(context), ct);
            return Respond(context, outcome, Accepted);
        });

        // API-10.2
        auth.MapPost("/otp/challenges/{challengeId:guid}/resend", async (Guid challengeId, HttpContext context,
            OtpChallengeService challenges, CancellationToken ct) =>
        {
            var outcome = await challenges.ResendAsync(challengeId, LocaleOf(context), ct);
            return Respond(context, outcome, Accepted);
        });

        // API-10.3
        auth.MapPost("/otp/verify", async (VerifyRequest request, HttpContext context, OtpVerifier verifier,
            CancellationToken ct) =>
        {
            var outcome = await verifier.VerifyAsync(request, OriginOf(context), ct);
            return Respond(context, outcome, signedIn => Results.Ok(signedIn));
        });

        // API-10.4
        auth.MapPost("/token/refresh", async (RefreshRequest request, HttpContext context, SessionService sessions,
            CancellationToken ct) =>
        {
            var outcome = await sessions.RefreshAsync(request.RefreshToken, ct);
            return Respond(context, outcome, signedIn => Results.Ok(signedIn));
        });

        // API-10.5 (signed-in only)
        auth.MapPost("/logout", async (LogoutRequest? request, HttpContext context, SessionService sessions,
            CancellationToken ct) =>
        {
            var userId = Guid.Parse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
            var sessionId = Guid.Parse(context.User.FindFirst(IdentityClaims.SessionId)!.Value);
            await sessions.LogoutAsync(userId, sessionId, request?.AllDevices ?? false, ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static IResult Accepted<T>(T body) => Results.Json(body, statusCode: StatusCodes.Status202Accepted);

    private static IResult Respond<T>(HttpContext context, Outcome<T> outcome, Func<T, IResult> onSuccess)
    {
        if (outcome.IsSuccess) return onSuccess(outcome.Value!);
        if (outcome.RetryAfterSeconds is { } retryAfterSeconds)
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        return Problems.ToResult(context, outcome.Error!);
    }

    private static RequestOrigin OriginOf(HttpContext context) => new(
        context.Connection.RemoteIpAddress?.ToString(),
        Truncate(context.Request.Headers[DeviceIdHeader].ToString(), MaxDeviceIdLength),
        Truncate(context.Request.Headers.UserAgent.ToString(), MaxUserAgentLength));

    private static string? Truncate(string value, int maxLength) =>
        value.Length == 0 ? null : value[..Math.Min(value.Length, maxLength)];

    private static string LocaleOf(HttpContext context) =>
        context.Request.Headers.AcceptLanguage.ToString().StartsWith("kn", StringComparison.OrdinalIgnoreCase)
            ? "kn" : "en";

    public sealed record RefreshRequest(string? RefreshToken);

    public sealed record LogoutRequest(bool? AllDevices);
}
