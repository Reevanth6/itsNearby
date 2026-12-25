using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Requests refused by a limit, by which one (BUG-030 design §7): whether the guests' limit is too low for people
/// behind one address is decided from this. Never whose: an id or an address isn't a label.
/// </summary>
public sealed class RequestLimitMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.RequestLimits";
    public const string RefusedTotal = "requests_refused_total";
    public const string LimitTag = "limit";

    /// <summary>An endpoint's own limit, as the one on checking codes.</summary>
    public const string EndpointLimit = "endpoint";

    private readonly Counter<long> _refused;

    public RequestLimitMetrics(IMeterFactory meters) => _refused = meters.Create(MeterName)
        .CreateCounter<long>(RefusedTotal, "{request}", "Requests refused by a rate limit, by which one.");

    public void RecordZeros()
    {
        foreach (var kind in Enum.GetValues<RequestLimitKind>()) Add(0, LabelOf(kind));
        Add(0, EndpointLimit);
    }

    /// <summary>On an endpoint with a limit of its own, either limit may have refused: it counts as that one.</summary>
    public void Record(HttpContext context) => Add(1,
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>() is null
            ? LabelOf(RequestLimits.KeyOf(context).Kind)
            : EndpointLimit);

    private static string LabelOf(RequestLimitKind kind) => kind switch
    {
        RequestLimitKind.SignedIn => "signed_in",
        RequestLimitKind.Lists => "lists",
        RequestLimitKind.Refresh => "refresh",
        _ => "guest"
    };

    private void Add(long count, string limit) => _refused.Add(count, MetricTags.Of(LimitTag, limit));
}
