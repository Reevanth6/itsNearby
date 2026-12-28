using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// BUG-065 (05 §4; security review ST-051 S-19): the numbers a branch had before a phone change are kept so that staff
/// can see a takeover and undo it. Daily, those of changes older than
/// <see cref="BranchContactOptions.PreviousPhonesKeptDays"/> are blanked. The row stays, with its time and who made the
/// change: the phone rule counts rows (01 §4.5). While a branch's phone changes wait for staff, its numbers stay.
/// </summary>
/// <remarks>
/// One statement in the job's transaction, that waits for nobody (CS-45): a row another transaction holds is left for
/// the next run. A flag raised while it runs loses nothing staff need, as it is about the last 30 days.
/// </remarks>
public sealed class ContactHistoryRetentionJob(BranchContactOptions options) : IJobHandler
{
    public const string JobTypeName = "provider.contact-history-retention";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.branch_contact_changes SET previous_phones = '{}'
            WHERE id IN (SELECT change.id
                         FROM provider.branch_contact_changes change
                         JOIN provider.branches branch ON branch.id = change.branch_id
                         WHERE cardinality(change.previous_phones) > 0
                           AND change.occurred_at < now() - make_interval(days => @PreviousPhonesKeptDays)
                           AND branch.contact_review_reason IS NULL
                         FOR NO KEY UPDATE OF change SKIP LOCKED)
            """, new { options.PreviousPhonesKeptDays }, job.Transaction, cancellationToken: ct));
}
