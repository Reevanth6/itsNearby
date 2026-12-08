using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>Retention of Search's logs ("Search:Retention"): query interpretation samples 30 days (03 §3.13).</summary>
public sealed class SearchRetentionOptions
{
    public const string Section = "Search:Retention";

    public int QueryInterpretationDays { get; set; } = 30;

    public void EnsureValid()
    {
        if (QueryInterpretationDays <= 0)
            throw new InvalidOperationException($"{Section}:QueryInterpretationDays must be greater than 0.");
    }
}

/// <summary>ARC-04.8 hourly purge of the query interpretation samples older than their retention (ST-032).</summary>
public sealed class SearchRetentionCleanup(IClock clock, SearchRetentionOptions options) : IJobHandler
{
    public const string JobTypeName = "search.retention-cleanup";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromHours(1));

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM search.query_interpretations WHERE created_at < @keptSince",
            new { keptSince = clock.UtcNow.AddDays(-options.QueryInterpretationDays) }, job.Transaction,
            cancellationToken: ct));
}
