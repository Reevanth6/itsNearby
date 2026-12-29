using Dapper;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// How long a claim's papers and words are kept (OD-11, DEC-035, DEC-099, DEC-100; ST-116 design §3): one rule, written
/// once in SQL for the daily job, its gauge and the person's data file. Each part reads the alias <c>claim</c>.
/// </summary>
internal static class ClaimRetention
{
    /// <summary>
    /// The time a claim's papers and words are kept until, NULL while it is open. A claim closed before it was ever
    /// sent in, by its time or by the person, is kept no longer: nobody of ours saw it. That takes its status, no
    /// <c>submitted_at</c> and no case, so a row put in by hand can't lose its papers at once (security review ST-116
    /// S-8). Reads <c>@rejectedDays</c>, <c>@approvedDays</c> and <c>@closedDays</c> (<see cref="Parameters"/>).
    /// </summary>
    public const string KeepUntilSql = """
        CASE WHEN claim.status IN ('EXPIRED', 'WITHDRAWN') AND claim.submitted_at IS NULL
                  AND NOT EXISTS (SELECT 1 FROM provider.verification_cases review WHERE review.claim_id = claim.id)
             THEN claim.closed_at
             ELSE claim.closed_at + make_interval(days => CASE claim.status
               WHEN 'REJECTED' THEN @rejectedDays
               WHEN 'APPROVED' THEN @approvedDays
               WHEN 'REVOKED' THEN @approvedDays
               ELSE @closedDays END)
        END
        """;

    /// <summary>
    /// A closed claim whose words are still there: never deleted, or deleted before it closed again with new ones. The
    /// predicate of <c>ix_claims_words_due</c> (migration 0079).
    /// </summary>
    public const string HasWordsSql = """
        (claim.closed_at IS NOT NULL
         AND (claim.words_deleted_at IS NULL OR claim.words_deleted_at < claim.closed_at))
        """;

    /// <summary>
    /// For the SET of an UPDATE that closes a claim (alias-free): one that was never sent in loses its note, the only
    /// words it has, as it closes. Every path that can close a DRAFT has it: its time (<see cref="ClaimExpiryJob"/>),
    /// the person (<see cref="ClaimService"/>) and the deletion of their account (<see cref="ClaimantDeletion"/>).
    /// </summary>
    public const string ForgetUnsentSql = """
        note = CASE WHEN status = 'DRAFT' THEN NULL ELSE note END,
        words_deleted_at = CASE WHEN status = 'DRAFT' THEN now() ELSE words_deleted_at END
        """;

    /// <summary>
    /// Each closed status with its days, to look for due words status by status through <c>ix_claims_words_due</c>. A
    /// claim never sent in loses its words as it closes (<see cref="ForgetUnsentSql"/>), so its shorter time isn't
    /// here.
    /// </summary>
    public const string PeriodsSql = """
        (VALUES ('REJECTED', @rejectedDays), ('APPROVED', @approvedDays), ('REVOKED', @approvedDays),
                ('WITHDRAWN', @closedDays), ('EXPIRED', @closedDays)) AS period(status, days)
        """;

    /// <summary>
    /// The time a claimant's draft of a listing is kept until (ST-119 design §4.6), NULL while the claim is open. It
    /// decides nothing, so it goes sooner than the claim's words: at once, or once the last day to appeal is over, or
    /// when the owner has left it unused. Reads <c>@appealWindowDays</c> and <c>@unusedListingDraftDays</c>.
    /// </summary>
    public const string ListingDraftKeepUntilSql = """
        CASE claim.status
          WHEN 'APPROVED' THEN claim.closed_at + make_interval(days => @unusedListingDraftDays)
          WHEN 'REJECTED' THEN claim.closed_at + make_interval(days => @appealWindowDays + 1)
          ELSE claim.closed_at END
        """;

    /// <summary>The periods these parts read, and what else a query takes.</summary>
    public static DynamicParameters Parameters(ClaimReviewOptions review, object? others = null)
    {
        var parameters = new DynamicParameters(others);
        parameters.Add("rejectedDays", review.RejectedRetentionDays);
        parameters.Add("approvedDays", review.ApprovedRetentionDays);
        parameters.Add("closedDays", review.ClosedRetentionDays);
        parameters.Add("appealWindowDays", review.AppealWindowDays);
        parameters.Add("unusedListingDraftDays", review.UnusedListingDraftDays);
        return parameters;
    }
}
