using System.Globalization;
using System.Threading.RateLimiting;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.Infrastructure;

/// <summary>
/// 03 §4.3 "writes by authenticated user 120/min" (security review ST-060 S-5): a token bucket per signed-in user on
/// every write under <c>/v1/provider/</c>, offers and the earlier provider endpoints alike. Provisional, so
/// configurable (<c>RateLimits:ProviderWritesPerUserPerMinute</c>), and checked when the host starts.
/// </summary>
public sealed class ProviderWriteLimitOptions
{
    public const string Section = "RateLimits";

    public int ProviderWritesPerUserPerMinute { get; set; } = 120;

    public static ProviderWriteLimitOptions From(IConfiguration configuration)
    {
        var options = new ProviderWriteLimitOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.ProviderWritesPerUserPerMinute <= 0)
            throw new InvalidOperationException(
                $"{Section}:{nameof(ProviderWritesPerUserPerMinute)} must be greater than 0.");
        return options;
    }
}

/// <summary>
/// The buckets, one per user id, in this process: each API replica counts its own, as the per-IP bucket does (stated,
/// design §23.3 S-5), until ADR-08 moves rate limits to a shared store. A singleton the container disposes, which stops
/// the partitioned limiter's timer (BUG-018).
/// </summary>
public sealed class ProviderWriteLimiter : IDisposable
{
    private static readonly TimeSpan Period = TimeSpan.FromMinutes(1);
    private readonly PartitionedRateLimiter<Guid> limiter;

    public ProviderWriteLimiter(ProviderWriteLimitOptions options)
    {
        var writesPerMinute = options.ProviderWritesPerUserPerMinute;
        limiter = PartitionedRateLimiter.Create<Guid, Guid>(userId => RateLimitPartition.GetTokenBucketLimiter(userId,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = writesPerMinute,
                TokensPerPeriod = writesPerMinute,
                ReplenishmentPeriod = Period,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    }

    /// <summary>
    /// Takes one write from the user's bucket; null when there was one, else how long to wait (a token bucket always
    /// says; were it not to, zero, which the answer raises to one second).
    /// </summary>
    public TimeSpan? TryTake(Guid userId)
    {
        using var lease = limiter.AttemptAcquire(userId);
        if (lease.IsAcquired) return null;
        lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter);
        return retryAfter;
    }

    public void Dispose() => limiter.Dispose();
}

/// <summary>The middleware that applies <see cref="ProviderWriteLimiter"/>.</summary>
public static class ProviderWriteLimits
{
    private const string ProviderPaths = "/v1/provider";

    public static IServiceCollection AddProviderWriteLimit(this IServiceCollection services,
        IConfiguration configuration) =>
        services.AddSingleton(ProviderWriteLimitOptions.From(configuration)).AddSingleton<ProviderWriteLimiter>();

    /// <summary>
    /// After authentication, so the caller's user id is known; before idempotency, so a refused write stores nothing
    /// (03 §1.4 steps 4–7). A guest's write is left to the endpoint, which answers 401.
    /// </summary>
    public static IApplicationBuilder UseProviderWriteLimit(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsProviderWrite(context.Request) && SignedInUsers.IdOf(context.User) is { } userId
                && context.RequestServices.GetRequiredService<ProviderWriteLimiter>().TryTake(userId) is { } wait)
            {
                context.Response.Headers.RetryAfter =
                    Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                await Problems.Write(context, new Error(ErrorCodes.RateLimited, "Too many changes; try again shortly.",
                    StatusCodes.Status429TooManyRequests));
                return;
            }
            await next(context);
        });

    private static bool IsProviderWrite(HttpRequest request) =>
        request.Path.StartsWithSegments(ProviderPaths, StringComparison.OrdinalIgnoreCase)
        && !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)
        && !HttpMethods.IsOptions(request.Method);
}
