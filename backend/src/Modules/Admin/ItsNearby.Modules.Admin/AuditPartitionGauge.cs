using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// ST-090's alert input (design ST-090 §8, ST-082 §6): how many months after the current one
/// <c>admin.audit_events</c> has a partition for. The daily maintenance keeps it at 2; below 2 it has stopped, and at
/// -1 audit writes, and the actions that write them, fail. Read from the catalog (<c>pg_inherits</c>), not the table.
/// Just after a month starts it reads 1 until that day's maintenance runs, so its alert rule (slice 3) must wait
/// an hour before it fires.
/// </summary>
public sealed class AuditPartitionGauge : IDatabaseGaugeSource
{
    public const string MonthsAhead = "audit_partition_months_ahead";

    public string Name => "audit";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
    [
        new(MonthsAhead, "{month}", "Months after the current one with an audit log partition (ST-090).")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct) =>
    [
        GaugeReading.Of(MonthsAhead,
            await AuditPartitionMaintenance.Months.MonthsReadyAheadAsync(connection, transaction, now, ct))
    ];
}
