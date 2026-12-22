using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// BUG-020 (ST-093 design §4.3, security ST-093 S-1): the two ways the daily retention job can fall behind, each the
/// age in seconds of the oldest case, 0 when none:
/// <list type="bullet">
/// <item><see cref="OldestDueSeconds"/>: evidence past its retention date and not purged. The job leaves a busy
/// claimant for its next run and purges one batch a run. Read through <c>ix_claim_evidence_due</c>.</item>
/// <item><see cref="OldestUndatedSeconds"/>: evidence of a claim closed (by its last move) that has no retention date
/// yet. The stamp leaves a row another transaction holds for its next run, so a row held day after day, or a stamp
/// that never dates a closed claim, would keep evidence past OD-11 with the first gauge at 0.</item>
/// </list>
/// Either past 2 days alerts (P3, <c>claim-evidence-retention-late</c>). The second reads every unpurged undated row
/// (open claims' too) each sample; evidence is a few rows per claim (bound it before growth, ADR-02).
/// </summary>
public sealed class ClaimEvidenceRetentionGauge : IDatabaseGaugeSource
{
    public const string OldestDueSeconds = "provider_claim_evidence_oldest_due_seconds";
    public const string OldestUndatedSeconds = "provider_claim_evidence_oldest_undated_seconds";

    public string Name => "claim-evidence-retention";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
    [
        new(OldestDueSeconds, "s",
            "Age of the oldest claim evidence past its retention date and not yet purged; 0 when none (OD-11)."),
        new(OldestUndatedSeconds, "s",
            "Time since the oldest closed claim with undated evidence closed; 0 when none (OD-11).")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        var ages = await connection.QuerySingleAsync<Ages>(new CommandDefinition("""
            SELECT
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(retention_until)), 0), 0)::float8
               FROM provider.claim_evidence
               WHERE purged_at IS NULL AND retention_until IS NOT NULL AND retention_until < @now) AS due,
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(closed.closed_at)), 0), 0)::float8
               FROM (SELECT coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                                      WHERE history.claim_id = claim.id AND history.to_status = claim.status),
                                     claim.decided_at, claim.updated_at) AS closed_at
                     FROM provider.claims claim
                     WHERE claim.status = ANY(@closedStatuses)
                       AND EXISTS (SELECT 1 FROM provider.claim_evidence evidence
                                   WHERE evidence.claim_id = claim.id AND evidence.purged_at IS NULL
                                     AND evidence.retention_until IS NULL)) closed) AS undated
            """, new { now, closedStatuses = ClaimEvidenceRetentionJob.ClosedStatuses }, transaction,
            cancellationToken: ct));
        return [GaugeReading.Of(OldestDueSeconds, ages.Due), GaugeReading.Of(OldestUndatedSeconds, ages.Undated)];
    }

    private sealed record Ages(double Due, double Undated);
}
