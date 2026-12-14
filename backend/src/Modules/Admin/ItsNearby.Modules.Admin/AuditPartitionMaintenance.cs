using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Admin;

/// <summary>
/// ARC-04.8 daily: keeps <c>admin.audit_events</c>' months (<see cref="MonthlyPartitions"/>), each made with its own
/// truncate guard (statement triggers are not cloned to partitions; security review ST-090), and drops months that
/// ended more than <see cref="AdminOptions.AuditRetentionDays"/> ago (OD-11, 3 years). Migration 0042 made the first
/// three by the same rule. A dead letter of this job is the alert that the months are running out (design ST-090 §8).
/// </summary>
public sealed class AuditPartitionMaintenance(IClock clock, AdminOptions options) : IJobHandler
{
    public const string JobTypeName = "admin.audit-partition-maintenance";

    public static readonly MonthlyPartitions Months = new("admin", "audit_events");

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return Months.MaintainAsync(job.Connection, job.Transaction, now, now.AddDays(-options.AuditRetentionDays),
            TruncateGuardOf, ct);
    }

    /// <summary>
    /// DB-00.14 for a new month: TRUNCATE raises, as UPDATE and DELETE do through the parent's trigger.
    /// </summary>
    public static string TruncateGuardOf(string monthName) => $"""
        CREATE TRIGGER trg_{monthName}_no_truncate BEFORE TRUNCATE ON admin.{monthName}
          FOR EACH STATEMENT EXECUTE FUNCTION platform.forbid_mutation();
        """;
}
