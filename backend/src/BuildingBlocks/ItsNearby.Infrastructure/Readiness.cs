using System.Diagnostics.Metrics;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Something the API must have before it takes traffic (ARC-09.3): <c>/health/ready</c> answers 503 until every
/// registered check is ready, so the load balancer routes elsewhere meanwhile. A check never goes back to not ready
/// for something the API can still serve without.
/// </summary>
public interface IReadinessCheck
{
    /// <summary>Shown in the 503 body: what the API is still waiting for.</summary>
    string Name { get; }

    bool IsReady { get; }
}

/// <summary>
/// <c>readiness_checks_pending</c> (ST-082, from ST-084): how many readiness checks this API process still waits for.
/// Above 0 for minutes is a replica stuck at <c>starting</c> (a taxonomy that can't load keeps it out of rotation),
/// which only the load balancer would otherwise notice. The callback reads the checks' flags, nothing else.
/// </summary>
public sealed class ReadinessMetrics
{
    public const string MeterName = "ItsNearby.Api";
    public const string PendingChecks = "readiness_checks_pending";

    public ReadinessMetrics(IMeterFactory meters, IEnumerable<IReadinessCheck> checks)
    {
        var allChecks = checks.ToArray();
        meters.Create(MeterName).CreateObservableGauge(PendingChecks,
            () => allChecks.Count(check => !check.IsReady), "{check}",
            "Readiness checks this API process still waits for (ARC-09.3).");
    }
}
