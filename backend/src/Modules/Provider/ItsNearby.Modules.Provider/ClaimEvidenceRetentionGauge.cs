using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// BUG-022 (ST-093 design §4.3, security ST-093 S-1), DEC-099 (ST-116 design §5): the ways a claim's papers or words
/// can be kept too long, each the age in seconds of the oldest case, 0 when none:
/// <list type="bullet">
/// <item><see cref="OldestDueSeconds"/>: evidence past its retention date and not purged. The job leaves a busy
/// claimant for its next run. Read through <c>ix_claim_evidence_due</c>.</item>
/// <item><see cref="OldestUndatedSeconds"/>: evidence of a closed claim that has no retention date yet, counted from
/// when the claim closed or the file was added, whichever is later: a rejected claim takes files for its appeal
/// (DEC-066), which wait only for the next daily run. The stamp leaves a row another transaction holds for its next
/// run, so a row held day after day would keep evidence past OD-11 with the first gauge at 0. Read through
/// <c>ix_claim_evidence_undated</c>: a few rows per open claim, then only those claims' rows.</item>
/// <item><see cref="OldestDueWordsSeconds"/>: a closed claim's words past their time and not deleted. The oldest claim
/// of each closed status, through <c>ix_claims_words_due</c>. A claim never sent in loses its words as it closes, so
/// its shorter time needs no reading here.</item>
/// <item><see cref="OldestLateDraftSeconds"/>: a claim never sent in and not closed after its last day, which keeps
/// both; counted from the end of that day in India, as <see cref="ClaimExpiryJob"/> does. Through
/// <c>ix_claims_drafts</c>.</item>
/// <item><see cref="OldestDueListingDraftSeconds"/>: what a claimant prepared for a listing, past its own time and not
/// deleted (ST-119 design §4.6). Reads every draft: at most one per claim, and gone soon after the claim closes.</item>
/// </list>
/// Any past 2 days alerts (P3, <c>claim-evidence-retention-late</c>).
/// </summary>
public sealed class ClaimEvidenceRetentionGauge(ClaimReviewOptions review) : IDatabaseGaugeSource
{
    public const string OldestDueSeconds = "provider_claim_evidence_oldest_due_seconds";
    public const string OldestUndatedSeconds = "provider_claim_evidence_oldest_undated_seconds";
    public const string OldestDueWordsSeconds = "provider_claim_words_oldest_due_seconds";
    public const string OldestLateDraftSeconds = "provider_claim_draft_oldest_late_seconds";
    public const string OldestDueListingDraftSeconds = "provider_claim_listing_draft_oldest_due_seconds";

    public string Name => "claim-evidence-retention";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
    [
        new(OldestDueSeconds, "s",
            "Age of the oldest claim evidence past its retention date and not yet purged; 0 when none (OD-11)."),
        new(OldestUndatedSeconds, "s",
            "Longest wait for a retention date of a closed claim's evidence; 0 when none (OD-11)."),
        new(OldestDueWordsSeconds, "s",
            "Age of the oldest claim words past their time and not yet deleted; 0 when none (DEC-099)."),
        new(OldestLateDraftSeconds, "s",
            "Age past its last day of the oldest claim never sent in and not yet closed; 0 when none (DEC-099)."),
        new(OldestDueListingDraftSeconds, "s",
            "Age of the oldest claimant's listing draft past its time and not yet deleted; 0 when none (ST-119).")
    ];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct)
    {
        var ages = await connection.QuerySingleAsync<Ages>(new CommandDefinition($"""
            SELECT
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(retention_until)), 0), 0)::float8
               FROM provider.claim_evidence
               WHERE purged_at IS NULL AND retention_until IS NOT NULL AND retention_until < @now) AS due,
              (SELECT coalesce(greatest(extract(epoch FROM @now - min(greatest(evidence.created_at, claim.closed_at))),
                        0), 0)::float8
               FROM provider.claim_evidence evidence
               JOIN provider.claims claim ON claim.id = evidence.claim_id
               WHERE evidence.purged_at IS NULL AND evidence.retention_until IS NULL
                 AND claim.closed_at IS NOT NULL) AS undated,
              (SELECT coalesce(greatest(extract(epoch FROM
                        @now - min(oldest.closed_at + make_interval(days => period.days))), 0), 0)::float8
               FROM {ClaimRetention.PeriodsSql}
               CROSS JOIN LATERAL (
                 SELECT claim.closed_at FROM provider.claims claim
                 WHERE claim.status = period.status AND {ClaimRetention.HasWordsSql}
                 ORDER BY claim.closed_at LIMIT 1) oldest) AS dueWords,
              (SELECT coalesce(greatest(extract(epoch FROM
                        @now - (date_trunc('day', min(claim.created_at) AT TIME ZONE 'Asia/Kolkata')
                                + make_interval(days => @draftDays + 1)) AT TIME ZONE 'Asia/Kolkata'), 0), 0)::float8
               FROM provider.claims claim WHERE claim.status = 'DRAFT') AS lateDraft,
              (SELECT coalesce(greatest(extract(epoch FROM
                        @now - min({ClaimRetention.ListingDraftKeepUntilSql})), 0), 0)::float8
               FROM provider.claim_listing_drafts draft
               JOIN provider.claims claim ON claim.id = draft.claim_id) AS dueListingDraft
            """, ClaimRetention.Parameters(review, new { now, draftDays = review.DraftDays }), transaction,
            cancellationToken: ct));
        return
        [
            GaugeReading.Of(OldestDueSeconds, ages.Due), GaugeReading.Of(OldestUndatedSeconds, ages.Undated),
            GaugeReading.Of(OldestDueWordsSeconds, ages.DueWords),
            GaugeReading.Of(OldestLateDraftSeconds, ages.LateDraft),
            GaugeReading.Of(OldestDueListingDraftSeconds, ages.DueListingDraft)
        ];
    }

    private sealed record Ages(double Due, double Undated, double DueWords, double LateDraft, double DueListingDraft);
}
