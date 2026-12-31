using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// The web's faults, by kind and by whose page (ST-088 design §4), and the app's (§9.4), for the alerts. The page, the
/// release and the place are in the log line: as labels they would grow without end. Anyone can send a report, so a
/// count is a sign, not a proof.
/// </summary>
public sealed class ClientErrorMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Analytics";
    public const string ErrorsTotal = "client_errors_total";
    public const string KindTag = "kind";
    public const string SurfaceTag = "surface";

    /// <summary>The kind of an app's report that broke a rule.</summary>
    public const string Refused = "refused";

    private static readonly string[] Surfaces = ["customer", "provider", "admin", ClientErrorRules.Unknown];

    private readonly Counter<long> _errors;

    public ClientErrorMetrics(IMeterFactory meters) => _errors = meters.Create(MeterName)
        .CreateCounter<long>(ErrorsTotal, "{error}", "Faults the web and the app reported, by kind and surface.");

    public void RecordZeros()
    {
        foreach (var kind in ClientErrorRules.Kinds)
            foreach (var surface in Surfaces)
                Add(0, kind, surface);
        foreach (var kind in AndroidErrorRules.CodeKinds.Concat(AndroidErrorRules.ExitKinds).Append(Refused))
            Add(0, kind, AndroidErrorRules.Platform);
    }

    public void Record(string kind, string surface) => Add(1, kind, surface);

    private void Add(long count, string kind, string surface) =>
        _errors.Add(count, MetricTags.Of(KindTag, kind), MetricTags.Of(SurfaceTag, surface));
}
