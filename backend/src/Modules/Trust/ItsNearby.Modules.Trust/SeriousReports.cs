using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Trust.Contracts;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// DEC-104 item 2: a report is a claim, and a rival can send one. So only a possible fraud counts, from
/// <see cref="ReportOptions.PeopleForSeriousReport"/> different people, until staff decide or their time to decide is
/// over: staff being late must not punish a shop. Every search reads this, from an index of the open frauds alone
/// (0084), which the limits on reports keep small (<see cref="ReportOptions.EveryoneFraudsPerHour"/>).
/// </summary>
internal sealed class SeriousReports(IDbConnectionFactory database, ReportOptions options) : ISeriousReports
{
    // The reason is written out, not a parameter: the index holds only the rows with it.
    private const string SubjectsSql = $"""
        SELECT subject_id FROM trust.report_cases
        WHERE status = 'OPEN' AND reason = '{ReportReasons.Suspicious}' AND staff_due_at > @at AND people >= @people
        """;

    public async Task<IReadOnlySet<Guid>> SubjectsAsync(DateTimeOffset at, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return (await connection.QueryAsync<Guid>(new CommandDefinition(SubjectsSql,
            new { at, people = options.PeopleForSeriousReport }, cancellationToken: ct))).ToHashSet();
    }
}
