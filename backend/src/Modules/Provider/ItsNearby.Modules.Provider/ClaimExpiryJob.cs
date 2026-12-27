using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// SM-02: claims that time closes, hourly (ARC-04.8). An information request unanswered for InfoRequestDays (14,
/// PROVISIONAL): it is dated by its status history row, as <c>updated_at</c> can't date it (the DB-00.14 trigger moves
/// it on any change to the claim, such as joining a conflict group). And a claim never sent in, DraftDays (90,
/// PROVISIONAL, DEC-099) after it was started, once that day is over in India: its page names the day, not the hour.
/// Its note goes at once, and its papers with the next daily retention. At most BatchSize claims of each per run,
/// skipping any a claimant is answering or sending in.
/// </summary>
public sealed class ClaimExpiryJob(IIdGenerator ids, ClaimReviewOptions review, IAuditLog audit) : IJobHandler
{
    public const string JobTypeName = "provider.claim-expiry";
    public const int BatchSize = 100;
    public const string NoResponseReason = "NO_RESPONSE";
    public const string NotSentReason = "NOT_SENT";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    // The windows are read on the database clock, as the appeal window is (ClaimAppeals.IsAppealableSql).
    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        await ExpireAsync(job, new Expiry("""
            SELECT claim.id, claim.business_id AS businessId FROM provider.claims claim
            WHERE claim.status = 'INFO_REQUESTED'
              AND (SELECT max(history.occurred_at) FROM provider.claim_status_history history
                   WHERE history.claim_id = claim.id AND history.to_status = 'INFO_REQUESTED')
                  < now() - make_interval(days => @days)
            ORDER BY claim.id LIMIT @batchSize
            FOR UPDATE OF claim SKIP LOCKED
            """, review.InfoRequestDays, ClaimStatuses.InfoRequested, NoResponseReason), ct);
        await ExpireAsync(job, new Expiry("""
            SELECT claim.id, claim.business_id AS businessId FROM provider.claims claim
            WHERE claim.status = 'DRAFT'
              AND claim.created_at < (date_trunc('day', now() AT TIME ZONE 'Asia/Kolkata')
                                      - make_interval(days => @days)) AT TIME ZONE 'Asia/Kolkata'
            ORDER BY claim.created_at, claim.id LIMIT @batchSize
            FOR UPDATE OF claim SKIP LOCKED
            """, review.DraftDays, ClaimStatuses.Draft, NotSentReason), ct);
    }

    /// <summary>
    /// One claim at a time: each history row takes an app-generated UUIDv7, and a run holds at most BatchSize of each
    /// kind. The claims trigger (DB-00.14) sets updated_at and bumps version, so If-Match sees the expiry.
    /// </summary>
    private async Task ExpireAsync(JobExecution job, Expiry expiry, CancellationToken ct)
    {
        var expired = (await job.Connection.QueryAsync<ExpiringClaim>(new CommandDefinition(expiry.FindSql,
            new { days = expiry.Days, batchSize = BatchSize }, job.Transaction, cancellationToken: ct))).ToList();
        // TODO(R0, ST-053): tell the claimant the claim expired, through the outbox, once notifications exist.
        foreach (var (claimId, businessId) in expired)
        {
            // A claim never sent in has no words but its note, and nobody will read it: it goes here (DEC-099).
            await job.Connection.ExecuteAsync(new CommandDefinition("""
                UPDATE provider.claims
                SET status = 'EXPIRED', note = CASE WHEN @isNeverSent THEN NULL ELSE note END,
                    words_deleted_at = CASE WHEN @isNeverSent THEN now() ELSE words_deleted_at END
                WHERE id = @claimId;
                INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, reason_code)
                VALUES (@historyId, @claimId, @From, 'EXPIRED', @Reason);
                UPDATE provider.verification_cases SET status = 'CLOSED', updated_at = now(), version = version + 1
                WHERE claim_id = @claimId;
                """, new
            {
                claimId, historyId = ids.NewId(), expiry.From, expiry.Reason,
                isNeverSent = expiry.From == ClaimStatuses.Draft
            }, job.Transaction, cancellationToken: ct));
            // ARC-05.1: no person moved it; a scheduled run has no correlation id, so the job is the cause.
            await audit.WriteAsync(job.Connection, job.Transaction, new AuditEntry(AuditActions.ClaimExpired,
                AuditCategories.Ownership, AuditTargets.Claim, claimId, AuditActor.System,
                job.CorrelationId.GetValueOrDefault(job.Id))
            {
                BusinessId = businessId, ReasonCode = expiry.Reason,
                Diff = new { from = expiry.From, to = ClaimStatuses.Expired }
            }, ct);
        }
    }

    /// <summary>One kind of claim that time closes: how it is found and locked, after how many days, and why.</summary>
    private sealed record Expiry(string FindSql, int Days, string From, string Reason);

    private sealed record ExpiringClaim(Guid Id, Guid BusinessId);
}
