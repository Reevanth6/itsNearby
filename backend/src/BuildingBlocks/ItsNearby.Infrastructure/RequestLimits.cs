using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Infrastructure;

/// <summary>A token bucket: this many requests at once, refilled at this many a minute.</summary>
public sealed class RequestBucketOptions
{
    /// <summary>One token each microsecond: the shortest refill a bucket can have.</summary>
    private const int MaximumPerMinute = 60_000_000;

    public int BurstRequests { get; set; }
    public int RequestsPerMinute { get; set; }

    internal void EnsureValid(string section)
    {
        if (BurstRequests <= 0)
            throw new InvalidOperationException($"{section}:{nameof(BurstRequests)} must be greater than 0.");
        if (RequestsPerMinute is <= 0 or > MaximumPerMinute)
            throw new InvalidOperationException(
                $"{section}:{nameof(RequestsPerMinute)} must be from 1 to {MaximumPerMinute}.");
    }

    /// <summary>One token at a time, so that a refusal's wait is the next token's, not a whole minute.</summary>
    internal TokenBucketRateLimiterOptions ToBucket() => new()
    {
        TokenLimit = BurstRequests,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromMinutes(1) / RequestsPerMinute,
        QueueLimit = 0,
        AutoReplenishment = true
    };
}

/// <summary>
/// 03 §4.3's limits on every request (BUG-030, <c>Docs/design/BUG-030-request-limits.md</c>). Provisional, so
/// configurable (<c>RateLimiting</c>), and checked when the host starts.
/// </summary>
public sealed class RequestLimitOptions
{
    public const string Section = "RateLimiting";

    /// <summary>Everything not named below, for each address.</summary>
    public RequestBucketOptions Guest { get; set; } = new() { BurstRequests = 20, RequestsPerMinute = 60 };

    /// <summary>A signed-in person's own work: a page of the dashboard makes 4 to 8 calls.</summary>
    public RequestBucketOptions SignedIn { get; set; } = new() { BurstRequests = 60, RequestsPerMinute = 300 };

    /// <summary>The categories and areas that forms read without a session, for each address.</summary>
    public RequestBucketOptions Lists { get; set; } = new() { BurstRequests = 100, RequestsPerMinute = 300 };

    /// <summary>Keeping a session, for each address.</summary>
    public RequestBucketOptions Refresh { get; set; } = new() { BurstRequests = 20, RequestsPerMinute = 60 };

    public static RequestLimitOptions From(IConfiguration configuration)
    {
        var options = new RequestLimitOptions();
        configuration.GetSection(Section).Bind(options);
        options.Guest.EnsureValid($"{Section}:{nameof(Guest)}");
        options.SignedIn.EnsureValid($"{Section}:{nameof(SignedIn)}");
        options.Lists.EnsureValid($"{Section}:{nameof(Lists)}");
        options.Refresh.EnsureValid($"{Section}:{nameof(Refresh)}");
        return options;
    }
}

/// <summary>Which bucket a request is counted in.</summary>
public enum RequestLimitKind
{
    Guest,
    SignedIn,
    Lists,
    Refresh
}

/// <summary>A bucket of its own for each: the kind, and the person's id or the address.</summary>
public readonly record struct RequestLimitKey(RequestLimitKind Kind, string Caller);

/// <summary>
/// Whose count a request goes to. A signed-in person's own work is counted by the person, so neither a shop's shared
/// connection nor its customers use it up. What can show other people's phones (search, a shop's page: 05 T-06, ST-041
/// S-3) stays counted by address, signed in or not. Buckets are per process until ADR-08 moves them to a shared store.
/// </summary>
public static class RequestLimits
{
    /// <summary>
    /// A person's own work. Every endpoint under these is written down in <c>RequestLimitTests</c>: a new one is
    /// decided there, as it must hold no other person's phone or have a limit of its own.
    /// </summary>
    private static readonly PathString[] PersonPaths = ["/v1/provider", "/v1/admin", "/v1/me", "/v1/media"];

    /// <summary>Public lists without a phone or a shop in them.</summary>
    private static readonly PathString[] ListPaths = ["/v1/categories", "/v1/category-clusters", "/v1/localities"];

    private static readonly PathString RefreshPath = "/v1/auth/token/refresh";

    public static bool IsPersonPath(PathString path) => IsUnder(PersonPaths, path);

    /// <summary>
    /// After authentication, so the caller is known: a valid access token's person. A missing, forged or expired one
    /// is an address. Never the refresh token or a device id, which a caller can make up.
    /// </summary>
    public static RequestLimitKey KeyOf(HttpContext context)
    {
        var path = context.Request.Path;
        if (IsPersonPath(path) && SignedInUsers.IdOf(context.User) is { } userId)
            return new RequestLimitKey(RequestLimitKind.SignedIn, userId.ToString());
        var kind = IsUnder(ListPaths, path) ? RequestLimitKind.Lists
            : IsUnder([RefreshPath], path) ? RequestLimitKind.Refresh
            : RequestLimitKind.Guest;
        return new RequestLimitKey(kind, IpPrefixes.KeyOf(context.Connection.RemoteIpAddress));
    }

    /// <summary>One limiter for all four: a host in the tests is let go by disposing it (BUG-018).</summary>
    public static PartitionedRateLimiter<HttpContext> CreateLimiter(RequestLimitOptions options) =>
        PartitionedRateLimiter.Create<HttpContext, RequestLimitKey>(context =>
            RateLimitPartition.GetTokenBucketLimiter(KeyOf(context), key => BucketOf(options, key.Kind).ToBucket()));

    /// <summary>The whole seconds to wait after a refusal, at least one.</summary>
    public static string RetryAfterOf(RateLimitLease refused)
    {
        refused.TryGetMetadata(MetadataName.RetryAfter, out var wait);
        return Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
    }

    private static RequestBucketOptions BucketOf(RequestLimitOptions options, RequestLimitKind kind) => kind switch
    {
        RequestLimitKind.SignedIn => options.SignedIn,
        RequestLimitKind.Lists => options.Lists,
        RequestLimitKind.Refresh => options.Refresh,
        _ => options.Guest
    };

    private static bool IsUnder(PathString[] prefixes, PathString path) =>
        prefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));
}
