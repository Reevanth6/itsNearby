using System.Diagnostics.Metrics;
using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Support;

/// <summary>
/// ST-080 C-6 and S-8: a refused contact reveal is noticed while it happens. The counter has no labels; who was
/// refused is in the log line beside it, never in a label (design §5).
/// </summary>
public sealed class GrievanceMetrics : IStartsAtZero
{
    public const string MeterName = "ItsNearby.Support";
    public const string ContactRevealsRefused = "grievance_contact_reveals_refused_total";

    private readonly Counter<long> _revealsRefused;

    public GrievanceMetrics(IMeterFactory meters)
    {
        _revealsRefused = meters.Create(MeterName).CreateCounter<long>(ContactRevealsRefused, "{reveal}",
            "Grievance contact reveals refused at the hourly limit (ST-080 C-6).");
    }

    public void RecordZeros() => _revealsRefused.Add(0);

    public void RecordRevealRefused() => _revealsRefused.Add(1);
}

/// <summary>
/// LEG-01 (ST-080): open grievances past their acknowledge or resolve date, by kind. Read through
/// <c>ix_grievance_open_due</c> (partial on <c>decided_at IS NULL</c>), so only open tickets are scanned. The alert is
/// P2 (DEC-049 Q3): the team is told in working hours, nobody is paged.
/// </summary>
public sealed class GrievanceSlaGauge : IDatabaseGaugeSource
{
    public const string SlaBreached = "grievance_sla_breached";
    public const string KindTag = "kind";
    public const string Acknowledge = "acknowledge";
    public const string Resolve = "resolve";

    public string Name => "grievances";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
    [
        new(SlaBreached, "{grievance}", "Open grievances past their acknowledge or resolve date, by kind (LEG-01).")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        var breached = await connection.QuerySingleAsync<Breaches>(new CommandDefinition("""
            SELECT count(*) FILTER (WHERE acknowledged_at IS NULL AND acknowledge_by < @now)::float8 AS acknowledge,
                   count(*) FILTER (WHERE resolve_by < @now)::float8 AS resolve
            FROM support.grievances WHERE decided_at IS NULL
            """, new { now }, transaction, cancellationToken: ct));
        return
        [
            GaugeReading.Of(SlaBreached, breached.Acknowledge, MetricTags.Of(KindTag, Acknowledge)),
            GaugeReading.Of(SlaBreached, breached.Resolve, MetricTags.Of(KindTag, Resolve))
        ];
    }

    private sealed record Breaches(double Acknowledge, double Resolve);
}
