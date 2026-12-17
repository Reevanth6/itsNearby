using ItsNearby.Modules.Search;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// What an answered search records (NFR-01, DEC-025 item 2): a write that can't be made in time or fails is logged and
/// forgotten. <see cref="SearchHistoryRecorderTests"/>, <see cref="ZeroResultLogTests"/> and
/// <see cref="SearchServiceTests"/> cover the writers that use it. Each write it gives up is counted in
/// <c>search_best_effort_skipped_total</c> under its work (ST-082, ST-033).
/// </summary>
public sealed class BestEffortWriterTests : IDisposable
{
    private const string Failure = "Could not write it";

    private readonly FakeConnections connections = new();
    private readonly MessageLogger<BestEffortWriter> logger = new();
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    private double Skipped() =>
        metrics.Sum(SearchMetrics.BestEffortSkipped, (SearchMetrics.WorkTag, BestEffortWork.History));

    [Fact]
    public async Task Waiting_for_a_connection_uses_up_none_of_the_writes_own_time()
    {
        // Together they take longer than the limit; each alone is well within it.
        connections.Wait = TimeSpan.FromMilliseconds(600);
        NpgsqlConnection? written = null;

        await WriteAsync(async (connection, limit) =>
        {
            await Task.Delay(600, limit);
            written = connection;
        }, recordTimeoutMs: 1000);

        Assert.NotNull(written);
        Assert.Same(connections.Latest, written);
        Assert.Empty(logger.Entries);
        Assert.Equal(0, Skipped());
    }

    [Fact]
    public async Task Without_a_connection_in_time_nothing_is_written_and_the_log_says_so_without_a_stack_trace()
    {
        // Expected for many searches at once while the database is busy.
        connections.Hang();
        var isWritten = false;

        await WriteAsync((_, _) =>
        {
            isWritten = true;
            return Task.CompletedTask;
        });

        Assert.False(isWritten);
        Assert.Equal([new LoggedEntry(LogLevel.Warning,
            "Could not write it: Waiting for a database connection took more than 50 ms.", HasException: false)],
            logger.Entries);
        Assert.Equal(1, Skipped());
    }

    [Fact]
    public async Task A_write_that_takes_too_long_is_stopped_and_logged_without_a_stack_trace()
    {
        await WriteAsync((_, limit) => EndlessWork.UntilCancelledAsync(limit));

        Assert.Equal([new LoggedEntry(LogLevel.Warning, "Could not write it: Writing took more than 50 ms.",
            HasException: false)], logger.Entries);
        Assert.Equal(1, Skipped());
    }

    [Fact]
    public async Task A_write_that_fails_is_logged_with_its_stack_trace()
    {
        await WriteAsync((_, _) => throw new NpgsqlException("The table is gone."));

        Assert.Equal([new LoggedEntry(LogLevel.Warning, Failure, HasException: true)], logger.Entries);
        Assert.Equal(1, Skipped());
    }

    [Fact]
    public async Task A_request_the_client_gave_up_on_stops_the_write_and_is_not_logged()
    {
        using var clientGaveUp = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WriteAsync(async (_, limit) =>
        {
            await clientGaveUp.CancelAsync();
            await EndlessWork.UntilCancelledAsync(limit);
        }, ct: clientGaveUp.Token));

        Assert.Empty(logger.Entries);
        Assert.Equal(0, Skipped());
    }

    private Task WriteAsync(Func<NpgsqlConnection, CancellationToken, Task> write, int recordTimeoutMs = 50,
        CancellationToken ct = default) =>
        new BestEffortWriter(connections, new SearchOptions { RecordTimeoutMs = recordTimeoutMs },
                new SearchMetrics(metrics.Factory))
            .WriteAsync(BestEffortWork.History, Failure, logger, write, ct);
}
