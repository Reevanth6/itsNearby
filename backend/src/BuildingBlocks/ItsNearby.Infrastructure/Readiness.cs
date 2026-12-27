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
/// The database part of <c>/health/ready</c>, asked at most once in <see cref="MaxAge"/> however many probes arrive
/// (security scan 2026-12-26): the endpoint is open and unlimited for the load balancer (BUG-003), so without this
/// a flood of probes would hold the API's few database connections. Probes inside the interval share one answer,
/// a failure too. A question that takes longer stays the only one until it is answered (BUG-037): a database that
/// hangs would else get another each second. It always ends, by the command timeout or the wait for a connection.
/// </summary>
public sealed class DatabaseReadiness(Func<Task<int?>> countAppliedMigrations, TimeProvider time)
{
    /// <summary>Shorter than any load balancer's probe interval, so no probe hears an answer older than one.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(1);

    private readonly Lock gate = new();
    private Task<int?>? latest;
    private long latestStartedAt;

    /// <summary>The number of applied migrations, or null when the database can't be reached.</summary>
    public Task<int?> AppliedMigrationCountAsync()
    {
        lock (gate)
        {
            if (latest is null || (latest.IsCompleted && time.GetElapsedTime(latestStartedAt) >= MaxAge))
            {
                latestStartedAt = time.GetTimestamp();
                latest = countAppliedMigrations();
            }
            return latest;
        }
    }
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
