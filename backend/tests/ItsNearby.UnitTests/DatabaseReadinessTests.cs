using ItsNearby.Infrastructure;

namespace ItsNearby.UnitTests;

/// <summary>
/// ARC-09.3 (security scan 2026-12-26): <c>/health/ready</c> asks the database at most once a second, however many
/// probes arrive, so an open, unlimited endpoint can't hold the API's database connections.
/// </summary>
public sealed class DatabaseReadinessTests
{
    [Fact]
    public async Task Probes_within_a_second_share_one_question_and_its_answer()
    {
        var time = new SteppedTime();
        var questions = 0;
        var readiness = new DatabaseReadiness(() => Task.FromResult<int?>(++questions), time);

        var first = await readiness.AppliedMigrationCountAsync();
        time.Advance(DatabaseReadiness.MaxAge - TimeSpan.FromMilliseconds(1));
        var second = await readiness.AppliedMigrationCountAsync();

        Assert.Equal((1, 1, 1), (first, second, questions));
    }

    [Fact]
    public async Task A_probe_a_second_later_asks_again()
    {
        var time = new SteppedTime();
        var questions = 0;
        var readiness = new DatabaseReadiness(() => Task.FromResult<int?>(++questions), time);

        await readiness.AppliedMigrationCountAsync();
        time.Advance(DatabaseReadiness.MaxAge);
        var later = await readiness.AppliedMigrationCountAsync();

        Assert.Equal((2, 2), (later, questions));
    }

    [Fact]
    public async Task Probes_that_arrive_while_the_question_is_open_wait_for_the_same_answer()
    {
        var answer = new TaskCompletionSource<int?>();
        var questions = 0;
        var readiness = new DatabaseReadiness(() =>
        {
            questions++;
            return answer.Task;
        }, new SteppedTime());

        var probes = Enumerable.Range(0, 50).Select(_ => readiness.AppliedMigrationCountAsync()).ToArray();
        answer.SetResult(72);

        Assert.All(await Task.WhenAll(probes), count => Assert.Equal(72, count));
        Assert.Equal(1, questions);
    }

    [Fact]
    public async Task A_question_open_for_longer_than_a_second_stays_the_only_one()
    {
        // BUG-037: a database that hangs got one more question a second, each holding a connection of the pool.
        var time = new SteppedTime();
        var open = new TaskCompletionSource<int?>();
        var questions = 0;
        var readiness = new DatabaseReadiness(
            () => ++questions == 1 ? open.Task : Task.FromResult<int?>(73), time);

        var probes = new List<Task<int?>>();
        for (var second = 0; second < 5; second++)
        {
            probes.Add(readiness.AppliedMigrationCountAsync());
            time.Advance(DatabaseReadiness.MaxAge);
        }
        var askedWhileOpen = questions;
        open.SetResult(null);
        var answers = await Task.WhenAll(probes);
        var next = await readiness.AppliedMigrationCountAsync();

        Assert.Equal(1, askedWhileOpen);
        Assert.All(answers, answer => Assert.Null(answer)); // every probe hears "unavailable"
        Assert.Equal((73, 2), (next, questions)); // and once it is answered, the next probe asks again
    }

    [Fact]
    public async Task An_unreachable_database_is_shared_for_the_second_too_then_asked_again()
    {
        var time = new SteppedTime();
        var answers = new Queue<int?>([null, 72]);
        var readiness = new DatabaseReadiness(() => Task.FromResult(answers.Dequeue()), time);

        var unreachable = await readiness.AppliedMigrationCountAsync();
        var stillShared = await readiness.AppliedMigrationCountAsync();
        time.Advance(DatabaseReadiness.MaxAge);
        var reachable = await readiness.AppliedMigrationCountAsync();

        Assert.Equal((null, null, 72), (unreachable, stillShared, reachable));
    }

    /// <summary>A clock that moves only when the test moves it.</summary>
    private sealed class SteppedTime : TimeProvider
    {
        private long ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => ticks;

        public void Advance(TimeSpan by) => ticks += by.Ticks;
    }
}
