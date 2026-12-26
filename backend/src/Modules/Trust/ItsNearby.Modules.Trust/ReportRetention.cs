using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// Hourly (ST-071 design §3): the limits' rows go after a day; a person's keys and words, and the staff's notes, when
/// their time is over; a closed case after two years. A note is only ever written as its case closes, so its own time
/// is the closing. Skips rows another transaction holds, so it never waits on a
/// request (CS-45).
/// </summary>
public sealed class ReportRetentionJob(IClock clock, ReportOptions options) : IJobHandler
{
    public const string JobTypeName = "trust.report-retention";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM trust.report_attempts WHERE created_at < @attemptsBefore;
            UPDATE trust.reports SET reporter_key = NULL, network_key = NULL
            WHERE id IN (SELECT id FROM trust.reports
                         WHERE reported_at < @keysBefore AND (reporter_key IS NOT NULL OR network_key IS NOT NULL)
                         FOR UPDATE SKIP LOCKED);
            UPDATE trust.reports SET details_enc = NULL, key_version = NULL
            WHERE id IN (SELECT report.id FROM trust.reports report
                         JOIN trust.report_cases reported ON reported.id = report.case_id
                         WHERE report.details_enc IS NOT NULL
                           AND (report.reported_at < @textBefore OR reported.closed_at < @closedBefore)
                         FOR UPDATE OF report SKIP LOCKED);
            UPDATE trust.report_case_events SET note_enc = NULL, key_version = NULL
            WHERE id IN (SELECT id FROM trust.report_case_events
                         WHERE note_enc IS NOT NULL AND created_at < @closedBefore
                         FOR UPDATE SKIP LOCKED);
            DELETE FROM trust.report_cases
            WHERE id IN (SELECT id FROM trust.report_cases WHERE status = 'CLOSED' AND closed_at < @casesBefore
                         FOR UPDATE SKIP LOCKED);
            """, new
        {
            attemptsBefore = now.AddDays(-1), keysBefore = now.AddDays(-options.KeysKeptDays),
            textBefore = now.AddDays(-options.TextKeptDaysAtMost),
            closedBefore = now.AddDays(-options.TextKeptDaysAfterClosing),
            casesBefore = now.AddDays(-options.ClosedCasesKeptDays)
        }, job.Transaction, cancellationToken: ct));
    }
}

/// <summary>
/// RPT-02.4 (ST-071 design §7): open cases past the staff's own time, read through <c>ix_report_case_queue</c>. The
/// alert is P2, as the grievances': the team is told in working hours, nobody is paged (DEC-049 Q3).
/// </summary>
public sealed class ReportsOverdueGauge : IDatabaseGaugeSource
{
    public const string ReportsOverdue = "reports_overdue";

    public string Name => "reports";

    public IReadOnlyList<GaugeDefinition> Gauges { get; } =
        [new(ReportsOverdue, "{report}", "Open report cases past the staff's time (RPT-02.4).")];

    public async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken ct) =>
        [GaugeReading.Of(ReportsOverdue, await connection.QuerySingleAsync<double>(new CommandDefinition(
            "SELECT count(*)::float8 FROM trust.report_cases WHERE status = 'OPEN' AND staff_due_at < @now",
            new { now }, transaction, cancellationToken: ct)))];
}
