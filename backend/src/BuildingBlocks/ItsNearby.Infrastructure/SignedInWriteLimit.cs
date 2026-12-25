using System.Threading.RateLimiting;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure;

/// <summary>
/// 03 §4.3 "writes by authenticated user 120/min" (security review ST-060 S-5): a token bucket per signed-in user on
/// every write to a person's own paths (<see cref="RequestLimits.IsPersonPath"/>): the provider's, and since BUG-030
/// the account's, the staff's and uploads. Provisional, so configurable (<c>RateLimits:WritesPerUserPerMinute</c>), and
/// checked when the host starts.
/// </summary>
public sealed class SignedInWriteLimitOptions
{
    public const string Section = "RateLimits";

    public int WritesPerUserPerMinute { get; set; } = 120;

    internal RequestBucketOptions Bucket =>
        new() { BurstRequests = WritesPerUserPerMinute, RequestsPerMinute = WritesPerUserPerMinute };

    public static SignedInWriteLimitOptions From(IConfiguration configuration)
    {
        var options = new SignedInWriteLimitOptions();
        configuration.GetSection(Section).Bind(options);
        options.Bucket.EnsureValid($"{Section}:{nameof(WritesPerUserPerMinute)}");
        return options;
    }
}

/// <summary>
/// The buckets, one per user id, in this process: each API replica counts its own, as the per-IP bucket does (stated,
/// design §23.3 S-5), until ADR-08 moves rate limits to a shared store. A singleton the container disposes, which stops
/// the partitioned limiter's timer (BUG-018).
/// </summary>
public sealed class SignedInWriteLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> limiter;

    public SignedInWriteLimiter(SignedInWriteLimitOptions options) =>
        limiter = PartitionedRateLimiter.Create<Guid, Guid>(userId =>
            RateLimitPartition.GetTokenBucketLimiter(userId, _ => options.Bucket.ToBucket()));

    /// <summary>Takes one write from the user's bucket; null when there was one, else the seconds to wait.</summary>
    public string? TryTake(Guid userId)
    {
        using var lease = limiter.AttemptAcquire(userId);
        return lease.IsAcquired ? null : RequestLimits.RetryAfterOf(lease);
    }

    public void Dispose() => limiter.Dispose();
}

/// <summary>The middleware that applies <see cref="SignedInWriteLimiter"/>.</summary>
public static class SignedInWriteLimits
{
    public static IServiceCollection AddSignedInWriteLimit(this IServiceCollection services,
        IConfiguration configuration) =>
        services.AddSingleton(SignedInWriteLimitOptions.From(configuration)).AddSingleton<SignedInWriteLimiter>();

    /// <summary>
    /// After authentication, so the caller's user id is known; before idempotency, so a refused write stores nothing
    /// (03 §1.4 steps 4–7). A guest's write is left to the endpoint, which answers 401.
    /// </summary>
    public static IApplicationBuilder UseSignedInWriteLimit(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsOwnWrite(context.Request) && SignedInUsers.IdOf(context.User) is { } userId
                && context.RequestServices.GetRequiredService<SignedInWriteLimiter>().TryTake(userId) is { } wait)
            {
                context.Response.Headers.RetryAfter = wait;
                await Problems.Write(context, new Error(ErrorCodes.RateLimited, "Too many changes; try again shortly.",
                    StatusCodes.Status429TooManyRequests));
                return;
            }
            await next(context);
        });

    private static bool IsOwnWrite(HttpRequest request) =>
        RequestLimits.IsPersonPath(request.Path)
        && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)
        && !HttpMethods.IsOptions(request.Method);
}
