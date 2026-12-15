using System.Data;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Retention of Search's logs ("Search:Retention"): query interpretation samples 30 days (03 §3.13), zero-result
/// counts 90 days (DEC-020 part 4) and searched-name counts 90 days (DEC-027 item 7), by their Indian day; the
/// zero-result report reads at most
/// <see cref="SearchZeroResultOptions.ReportMaxDays"/> of them.
/// </summary>
public sealed class SearchRetentionOptions
{
    public const string Section = "Search:Retention";

    public int QueryInterpretationDays { get; set; } = 30;

    public int ZeroResultDays { get; set; } = 90;

    public int SearchedNameDays { get; set; } = 90;

    public void EnsureValid()
    {
        if (QueryInterpretationDays <= 0)
            throw new InvalidOperationException($"{Section}:QueryInterpretationDays must be greater than 0.");
        if (ZeroResultDays <= 0)
            throw new InvalidOperationException($"{Section}:ZeroResultDays must be greater than 0.");
        if (SearchedNameDays <= 0)
            throw new InvalidOperationException($"{Section}:SearchedNameDays must be greater than 0.");
    }
}

/// <summary>
/// ARC-04.8 hourly purge of the query interpretation samples (ST-032), the zero-result counts (ST-033) and the
/// searched-name counts (ST-037) older than their retention: a counted row goes once its Indian day is more than
/// <c>ZeroResultDays</c> or <c>SearchedNameDays</c> days ago.
/// </summary>
public sealed class SearchRetentionCleanup(IClock clock, SearchRetentionOptions options) : IJobHandler
{
    public const string JobTypeName = "search.retention-cleanup";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var parameters = new DynamicParameters(
            new { interpretationsKeptSince = now.AddDays(-options.QueryInterpretationDays) });
        parameters.Add("zeroResultsKeptFromDay",
            ZeroResultLog.IndianDayOf(now).AddDays(1 - options.ZeroResultDays), DbType.Date);
        parameters.Add("searchedNamesKeptFromDay",
            ZeroResultLog.IndianDayOf(now).AddDays(1 - options.SearchedNameDays), DbType.Date);
        return job.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM search.query_interpretations WHERE created_at < @interpretationsKeptSince;
            DELETE FROM search.zero_result_searches WHERE day < @zeroResultsKeptFromDay;
            DELETE FROM search.searched_names WHERE day < @searchedNamesKeptFromDay;
            """, parameters, job.Transaction, cancellationToken: ct));
    }
}
