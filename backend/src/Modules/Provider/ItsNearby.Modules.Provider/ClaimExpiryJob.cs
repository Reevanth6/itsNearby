using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// SM-02: an information request unanswered for InfoRequestDays (14, PROVISIONAL) expires the claim, hourly
/// (ARC-04.8). The request is dated by its status history row: <c>updated_at</c> can't date it, since the DB-00.14
/// trigger moves it on any change to the claim, such as joining a conflict group.
/// At most BatchSize claims per run, skipping any a claimant is answering.
/// </summary>
public sealed class ClaimExpiryJob(IIdGenerator ids, IClock clock, ClaimReviewOptions review) : IJobHandler
{
    public const string JobTypeName = "provider.claim-expiry";
    public const int BatchSize = 100;
    public const string NoResponseReason = "NO_RESPONSE";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var expired = (await job.Connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT claim.id FROM provider.claims claim
            WHERE claim.status = 'INFO_REQUESTED'
              AND (SELECT max(history.occurred_at) FROM provider.claim_status_history history
                   WHERE history.claim_id = claim.id AND history.to_status = 'INFO_REQUESTED') < @before
            ORDER BY claim.id LIMIT @batchSize
            FOR UPDATE OF claim SKIP LOCKED
            """, new { before = clock.UtcNow.AddDays(-review.InfoRequestDays).UtcDateTime, batchSize = BatchSize },
            job.Transaction, cancellationToken: ct))).ToList();
        foreach (var claimId in expired)
            await job.Connection.ExecuteAsync(new CommandDefinition("""
                UPDATE provider.claims SET status = 'EXPIRED' WHERE id = @claimId;
                INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, reason_code)
                VALUES (@historyId, @claimId, 'INFO_REQUESTED', 'EXPIRED', @reason);
                UPDATE provider.verification_cases SET status = 'CLOSED', updated_at = now(), version = version + 1
                WHERE claim_id = @claimId;
                """, new { claimId, historyId = ids.NewId(), reason = NoResponseReason },
                job.Transaction, cancellationToken: ct));
    }
}
