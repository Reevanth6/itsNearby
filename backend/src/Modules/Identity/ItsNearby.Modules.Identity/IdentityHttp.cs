using ItsNearby.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Identity;

/// <summary>Turns service outcomes into HTTP results for the Identity endpoints (03 §4.2 problem+json).</summary>
internal static class IdentityHttp
{
    public static IResult Accepted<T>(T body) => Results.Json(body, statusCode: StatusCodes.Status202Accepted);

    public static IResult Respond<T>(HttpContext context, Outcome<T> outcome, Func<T, IResult> onSuccess)
    {
        if (outcome.IsSuccess) return onSuccess(outcome.Value);
        if (outcome.RetryAfterSeconds is { } retryAfterSeconds)
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        return Problems.ToResult(context, outcome.Error);
    }
}
