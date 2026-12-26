using System.Net;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Trust;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-071 in the worker (design §3, §7): what a case keeps of people goes when its time is over, and the cases past the
/// staff's own time are counted for the alert.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ReportRetentionTests(PostgresFixture database) : ReportTestBase(database)
{
    [Fact]
    public async Task What_a_case_keeps_of_people_goes_when_its_time_is_over()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var now = DateTimeOffset.UtcNow;
        var shop = await PublicBranchAsync(host);
        var ages = new Dictionary<string, (string Reason, int Reported, int? Closed)>
        {
            ["fresh"] = ("WRONG_PHONE", 1, null), ["keys gone"] = ("WRONG_HOURS", 91, null),
            ["never closed"] = ("WRONG_LOCATION", 181, null), ["closed"] = ("WRONG_COVERAGE", 91, 89),
            ["closed long ago"] = ("PERMANENTLY_CLOSED", 100, 91), ["two years"] = ("OTHER", 731, 731)
        };
        var cases = new Dictionary<string, Guid>();
        foreach (var (name, (reason, reported, closed)) in ages)
        {
            await ReportedAsync(host, shop.BranchId, reason, Words);
            var caseId = cases[name] = await CaseOfAsync(shop.BranchId, reason);
            if (closed is { } daysAgo)
            {
                Assert.Equal(HttpStatusCode.OK, (await StaffActAsync(host, staff.Token, caseId, "decision",
                    new { outcome = "FIXED", note = "Rang them." })).StatusCode);
                await ExecuteAsync("""
                    UPDATE trust.report_cases SET closed_at = @at WHERE id = @caseId;
                    UPDATE trust.report_case_events SET created_at = @at WHERE case_id = @caseId;
                    """, new { caseId, at = now.AddDays(-daysAgo) });
            }
            await ExecuteAsync("UPDATE trust.reports SET reported_at = @at WHERE case_id = @caseId",
                new { caseId, at = now.AddDays(-reported) });
        }
        var (old, recent) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await ExecuteAsync("""
            INSERT INTO trust.report_attempts (id, is_fraud, created_at)
            VALUES (@old, true, @before), (@recent, true, @now)
            """, new { old, recent, before = now.AddHours(-25), now });

        await PurgeAsync(now);

        async Task<string> KeptAsync(string name) => await ScalarAsync<string>("""
            SELECT coalesce((SELECT concat_ws(' ', CASE WHEN report.reporter_key IS NOT NULL THEN 'keys' END,
                                              CASE WHEN report.details_enc IS NOT NULL THEN 'text' END,
                                              (SELECT 'note' FROM trust.report_case_events noted
                                               WHERE noted.case_id = report.case_id AND noted.note_enc IS NOT NULL))
                             FROM trust.reports report WHERE report.case_id = @id), 'gone')
            """, new { id = cases[name] });
        Assert.Equal("keys text", await KeptAsync("fresh"));
        Assert.Equal("text", await KeptAsync("keys gone"));
        Assert.Equal("", await KeptAsync("never closed"));
        Assert.Equal("text note", await KeptAsync("closed"));
        Assert.Equal("", await KeptAsync("closed long ago"));
        Assert.Equal("gone", await KeptAsync("two years"));
        Assert.Equal(recent, await ScalarAsync<Guid>(
            "SELECT id FROM trust.report_attempts WHERE id IN (@old, @recent)", new { old, recent }));
        // Staff still read a case whose words are gone.
        Assert.Null(Assert.Single((await StaffReadAsync(host, staff.Token, cases["closed long ago"]))
            .GetProperty("texts").EnumerateArray()).GetProperty("details").GetString());
    }

    [Fact]
    public async Task The_overdue_count_is_of_open_cases_past_the_staffs_time()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var before = await OverdueAsync();
        foreach (var reason in new[] { Fraud, "OTHER", "WRONG_PHONE" })
            await ReportedAsync(host, shop.BranchId, reason, Words);
        await ExecuteAsync("""
            UPDATE trust.report_cases SET staff_due_at = now() - interval '1 minute'
            WHERE branch_id = @BranchId AND reason <> 'WRONG_PHONE';
            UPDATE trust.report_cases SET status = 'CLOSED', outcome = 'FIXED', closed_at = now()
            WHERE branch_id = @BranchId AND reason = 'OTHER';
            """, new { shop.BranchId });

        Assert.Equal(before + 1, await OverdueAsync());
    }

    private async Task<double> OverdueAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        return Assert.Single(await new ReportsOverdueGauge().ReadAsync(connection, transaction, DateTimeOffset.UtcNow,
            CancellationToken.None)).Value;
    }

    private async Task PurgeAsync(DateTimeOffset now)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var job = new ReportRetentionJob(new FixedClock(now), new ReportOptions());
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
