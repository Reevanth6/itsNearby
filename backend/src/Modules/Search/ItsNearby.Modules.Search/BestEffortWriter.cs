using ItsNearby.Infrastructure;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Writes what an answered search leaves behind: the user's history (ENG-02), a zero-result count (DEC-020), an
/// interpretation sample (03 §3.13). Best effort (NFR-01): a write waits at most
/// <see cref="SearchOptions.RecordTimeoutMs"/> for a connection and may then take as long again, so a busy pool doesn't
/// use up the write's own time (DEC-025 item 2). One that fails or takes longer is logged, and the answer stands.
/// </summary>
internal sealed class BestEffortWriter(IDbConnectionFactory database, SearchOptions options, SearchMetrics metrics)
{
    /// <param name="work">
    /// What <c>search_best_effort_skipped_total</c> counts it as (<see cref="BestEffortWork"/>).
    /// </param>
    /// <param name="failure">What the log says when the write wasn't made.</param>
    /// <param name="logger">The caller's, so the log names it.</param>
    /// <param name="write">
    /// Runs on the connection it is given and must not open another: while it holds one and waits for a second, others
    /// doing the same could hold every connection of the pool (CS-45).
    /// </param>
    /// <param name="ct">The request's cancellation, which is passed on and not logged.</param>
    public async Task WriteAsync(string work, string failure, ILogger logger,
        Func<NpgsqlConnection, CancellationToken, Task> write, CancellationToken ct)
    {
        try
        {
            await using var connection = await TimeLimit.RunAsync("Waiting for a database connection",
                options.RecordTimeoutMs, database.OpenAsync, ct);
            await TimeLimit.RunAsync("Writing", options.RecordTimeoutMs, limit => write(connection, limit), ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            metrics.RecordSkipped(work);
            // A timeout is expected while the database is busy, and then for many searches: no stack trace.
            if (exception is TimeoutException) logger.LogWarning("{Failure}: {Reason}", failure, exception.Message);
            else logger.LogWarning(exception, "{Failure}", failure);
        }
    }
}
