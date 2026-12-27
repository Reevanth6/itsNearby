using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// DEC-099 (AC-ID-05.a; security review BUG-032 S-6; ST-116 design §5): deletes the words of a claimant's due claims:
/// the claim's note and the message with its decision, the replies, the appeals' reasons and decisions, and staff's
/// notes on the case. The rows stay, with their dates, statuses and reason codes: an appeal's row is what allows one
/// appeal per rejection, and a reply's is the record of it.
/// </summary>
internal sealed class ClaimWordsPurge(ClaimReviewOptions review, IAuditLog audit)
{
    /// <summary>
    /// In the daily job's transaction, under the claimant lock it holds. Four statements in this order: the guard of
    /// the two append-only tables (migration 0079) lets a note go only once its claim says its words are deleted. A
    /// claim row another transaction holds is left for the next run (BUG-022); the rows under it are written by nobody
    /// once the claim is closed.
    /// </summary>
    /// <returns>How many claims lost their words.</returns>
    public async Task<int> DeleteAsync(JobExecution job, Guid claimant, int maximumClaims, CancellationToken ct)
    {
        var claims = (await job.Connection.QueryAsync<(Guid Id, Guid BusinessId)>(new CommandDefinition($"""
            WITH due AS MATERIALIZED (
              SELECT claim.id
              FROM provider.claims claim
              WHERE claim.claimant_user_id = @claimant
                AND {ClaimRetention.HasWordsSql} AND {ClaimRetention.KeepUntilSql} < now()
              ORDER BY claim.closed_at, claim.id
              LIMIT @maximumClaims
              FOR NO KEY UPDATE OF claim SKIP LOCKED)
            UPDATE provider.claims claim SET note = NULL, decision_note = NULL, words_deleted_at = now()
            FROM due
            WHERE claim.id = due.id
            RETURNING claim.id, claim.business_id
            """, new
        {
            claimant, maximumClaims, rejectedDays = review.RejectedRetentionDays,
            approvedDays = review.ApprovedRetentionDays, closedDays = review.ClosedRetentionDays
        }, job.Transaction, cancellationToken: ct))).ToList();
        if (claims.Count == 0) return 0;

        await job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claim_appeals
            SET reason = NULL, decision_note = NULL, updated_at = now(), version = version + 1
            WHERE claim_id = ANY(@claimIds);
            UPDATE provider.claim_responses SET note = NULL WHERE claim_id = ANY(@claimIds) AND note IS NOT NULL;
            UPDATE provider.verification_case_notes staffs SET note = NULL
            FROM provider.verification_cases review
            WHERE review.id = staffs.case_id AND review.claim_id = ANY(@claimIds) AND staffs.note IS NOT NULL;
            """, new { claimIds = claims.Select(claim => claim.Id).ToArray() }, job.Transaction,
            cancellationToken: ct));
        foreach (var claim in claims)
            await audit.WriteAsync(job.Connection, job.Transaction, new AuditEntry(AuditActions.ClaimWordsDeleted,
                AuditCategories.Privacy, AuditTargets.Claim, claim.Id, AuditActor.System,
                job.CorrelationId.GetValueOrDefault(job.Id))
            {
                BusinessId = claim.BusinessId
            }, ct);
        return claims.Count;
    }
}
