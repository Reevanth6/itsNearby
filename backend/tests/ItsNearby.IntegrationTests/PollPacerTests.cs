using ItsNearby.Worker;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>BUG-016: the pace and the log of one polling loop. The loops themselves: WorkerOutageTests.</summary>
public sealed class PollPacerTests
{
    private readonly RecordingLogger _logger = new();

    [Fact]
    public void A_repeated_failure_is_one_line_with_the_count_and_the_next_try()
    {
        var pacer = CreatePacer();

        pacer.RecordFailure(new InvalidOperationException("down"));
        pacer.RecordFailure(new InvalidOperationException("down"));

        Assert.Equal(
            [
                "Test work failed; next try in 1 s",
                "Test work failed with the same error, 2 times in a row; next try in 2 s"
            ],
            _logger.Entries.Select(entry => entry.Message));
    }

    public static TheoryData<Exception> OtherErrors => new()
    {
        new InvalidOperationException("another message", new TimeoutException("cause")),
        new NotSupportedException("down", new TimeoutException("cause")),
        new InvalidOperationException("down", new TimeoutException("another cause"))
    };

    [Theory]
    [MemberData(nameof(OtherErrors))]
    public void A_different_error_during_an_outage_is_logged_with_its_stack_trace(Exception otherError)
    {
        var pacer = CreatePacer();

        pacer.RecordFailure(new InvalidOperationException("down", new TimeoutException("cause")));
        pacer.RecordFailure(otherError);

        Assert.Equal(otherError, _logger.Entries.Last().Exception);
    }

    [Fact]
    public async Task The_wait_is_back_to_normal_once_the_work_succeeds()
    {
        var pacer = CreatePacer();
        var waits = new RecordingTimeProvider(waitsToRecord: 2);
        pacer.RecordFailure(new InvalidOperationException("down"));
        pacer.RecordFailure(new InvalidOperationException("down"));
        await pacer.WaitForNextPollAsync(waits, CancellationToken.None);

        pacer.RecordSuccess();
        using var stopping = new CancellationTokenSource();
        var nextWait = pacer.WaitForNextPollAsync(waits, stopping.Token);
        var waitSeconds = await waits.WaitForAllAsync();
        await stopping.CancelAsync();
        await nextWait;

        Assert.Equal([2, 1], waitSeconds);
    }

    [Fact]
    public void Success_without_a_failure_before_it_logs_nothing()
    {
        CreatePacer().RecordSuccess();

        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void The_wait_stays_30_seconds_however_long_the_outage_lasts()
    {
        // 2,000 failures are over 16 hours; doubled that often, the wait is past the largest double.
        var pacer = CreatePacer();

        for (var failure = 0; failure < 2000; failure++) pacer.RecordFailure(new InvalidOperationException("down"));

        Assert.EndsWith("2000 times in a row; next try in 30 s", _logger.Entries.Last().Message);
        Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Error && entry.Exception is not null);
    }

    private PollPacer CreatePacer() => new(_logger, "Test work", TimeSpan.FromSeconds(1));
}
