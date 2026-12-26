using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// Reports refused at a limit, by which one (ST-071 design §7). "everyone" has an alert: honest reports are refused
/// then too. No label says who, or about whom.
/// </summary>
public sealed class ReportMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Trust";
    public const string ReportsRefused = "reports_refused_total";
    public const string LimitTag = "limit";

    private static readonly string[] Limits =
        [ReportLimits.Device, ReportLimits.Network, ReportLimits.Everyone, ReportLimits.Branch];

    private readonly Counter<long> _refused;

    public ReportMetrics(IMeterFactory meters)
    {
        _refused = meters.Create(MeterName).CreateCounter<long>(ReportsRefused, "{report}",
            "Reports of wrong information refused at a limit, by limit (ST-071).");
    }

    public void RecordZeros()
    {
        foreach (var limit in Limits) _refused.Add(0, MetricTags.Of(LimitTag, limit));
    }

    internal void RecordRefused(string limit) => _refused.Add(1, MetricTags.Of(LimitTag, limit));
}
