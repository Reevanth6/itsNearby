using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// BUG-022 (ST-093 design §4.3, security ST-093 S-1): the two ways the daily retention job can fall behind, each the
/// age in seconds of the oldest case, 0 when none:
/// <list type="bullet">
/// <item><see cref="OldestDueSeconds"/>: evidence past its retention date and not purged. The job leaves a busy
/// claimant for its next run and purges one batch a run. Read through <c>ix_claim_evidence_due</c>.</item>
/// <item><see cref="OldestUndatedSeconds"/>: evidence of a closed claim that has no retention date yet, counted from
/// when the claim closed (its last move) or the file was added, whichever is later: a rejected claim takes files for
/// its appeal (DEC-066), which wait only for the next daily run. The stamp leaves a row another transaction holds for
/// its next run, so a row held day after day, or a stamp that never dates a closed claim, would keep evidence past
/// OD-11 with the first gauge at 0.</item>
/// </list>
/// Either past 2 days alerts (P3, <c>claim-evidence-retention-late</c>). The second reads the unpurged undated rows
/// through <c>ix_claim_evidence_undated</c> (migration 0066): a few per open claim, then only those claims' rows.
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
            "Longest wait for a retention date of a closed claim's evidence; 0 when none (OD-11).")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        var ages = await connection.QuerySingleAsync<Ages>(new CommandDefinition("""
            SELECT
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(retention_until)), 0), 0)::float8
               FROM provider.claim_evidence
               WHERE purged_at IS NULL AND retention_until IS NOT NULL AND retention_until < @now) AS due,
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(greatest(evidence.created_at,
                        coalesce((SELECT max(history.occurred_at) FROM provider.claim_status_history history
                                  WHERE history.claim_id = claim.id AND history.to_status = claim.status),
                                 claim.decided_at, claim.updated_at)))), 0), 0)::float8
               FROM provider.claim_evidence evidence
               JOIN provider.claims claim ON claim.id = evidence.claim_id
               WHERE evidence.purged_at IS NULL AND evidence.retention_until IS NULL
                 AND claim.status = ANY(@closedStatuses)) AS undated
            """, new { now, closedStatuses = ClaimEvidenceRetentionJob.ClosedStatuses }, transaction,
            cancellationToken: ct));
        return [GaugeReading.Of(OldestDueSeconds, ages.Due), GaugeReading.Of(OldestUndatedSeconds, ages.Undated)];
    }

    private sealed record Ages(double Due, double Undated);
}
