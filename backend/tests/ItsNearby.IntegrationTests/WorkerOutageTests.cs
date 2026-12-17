using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-016: how the worker's polling loops ride out a database outage, without flooding the log (ARC-09).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class WorkerOutageTests(PostgresFixture database)
{
    private static readonly Dictionary<string, IJobHandler> NoHandlers = [];

    private readonly RecordingLogger _logger = new();

    [Fact]
    public async Task A_job_runner_logs_one_stack_trace_for_the_whole_outage()
    {
        var runner = CreateRunner(await CreateBrokenDataSourceAsync());

        for (var run = 0; run < 3; run++) await runner.RunSafelyAsync(NoHandlers, CancellationToken.None);

        Assert.Equal(3, _logger.Entries.Count(entry => entry.Level == LogLevel.Error));
        Assert.Single(_logger.Entries, entry => entry.Exception is not null);
    }

    [Fact]
    public async Task The_outbox_dispatcher_logs_one_stack_trace_for_the_whole_outage()
    {
        var dispatcher = CreateDispatcher(await CreateBrokenDataSourceAsync());

        for (var cycle = 0; cycle < 3; cycle++) await dispatcher.DispatchSafelyAsync(CancellationToken.None);

        Assert.Equal(3, _logger.Entries.Count(entry => entry.Level == LogLevel.Error));
        Assert.Single(_logger.Entries, entry => entry.Exception is not null);
    }

    [Fact]
    public async Task A_job_runner_waits_longer_after_each_failure_up_to_30_seconds()
    {
        var waits = new RecordingTimeProvider(waitsToRecord: 7);
        var runner = CreateRunner(await CreateBrokenDataSourceAsync(), waits);

        await runner.StartAsync(CancellationToken.None);
        var waitSeconds = await waits.WaitForAllAsync();
        await runner.StopAsync(CancellationToken.None);

        Assert.Equal([1, 2, 4, 8, 16, 30, 30], waitSeconds);
    }

    [Fact]
    public async Task The_outbox_dispatcher_waits_longer_after_each_failure_up_to_30_seconds()
    {
        var waits = new RecordingTimeProvider(waitsToRecord: 8);
        var dispatcher = CreateDispatcher(await CreateBrokenDataSourceAsync(), waits);

        await dispatcher.StartAsync(CancellationToken.None);
        var waitSeconds = await waits.WaitForAllAsync();
        await dispatcher.StopAsync(CancellationToken.None);

        Assert.Equal([0.5, 1, 2, 4, 8, 16, 30, 30], waitSeconds);
    }

    [Fact]
    public async Task A_job_runner_reports_the_end_of_an_outage_and_the_next_one_in_full()
    {
        var outage = new Outage();
        await using var dataSource = CreateDataSource(outage);
        var runner = CreateRunner(dataSource);

        await PassThroughTwoOutagesAsync(outage, () => runner.RunSafelyAsync(NoHandlers, CancellationToken.None));

        AssertTwoOutagesLogged("Job run on queue 'default'");
    }

    [Fact]
    public async Task The_outbox_dispatcher_reports_the_end_of_an_outage_and_the_next_one_in_full()
    {
        var outage = new Outage();
        await using var dataSource = CreateDataSource(outage);
        var dispatcher = CreateDispatcher(dataSource);

        await PassThroughTwoOutagesAsync(outage, () => dispatcher.DispatchSafelyAsync(CancellationToken.None));

        AssertTwoOutagesLogged("Outbox dispatch cycle");
    }

    [Fact]
    public async Task A_job_whose_handler_fails_does_not_slow_its_runner()
    {
        // ARC-04.5: the job has its own backoff. The runner goes on with the next job, and logs no failure of its own.
        var handler = new FailingHandler();
        await EnqueueAsync(handler.JobType);
        var runner = CreateRunner(database.DataSource);

        var hasRun = await runner.RunSafelyAsync(
            new Dictionary<string, IJobHandler> { [handler.JobType] = handler }, CancellationToken.None);

        Assert.True(hasRun);
        Assert.Equal([LogLevel.Warning], _logger.Entries.Select(entry => entry.Level));
    }

    /// <summary>A healthy poll, an outage of two failures, two healthy polls, then the next outage.</summary>
    private static async Task PassThroughTwoOutagesAsync(Outage outage, Func<Task> pollAsync)
    {
        await pollAsync();
        outage.IsOngoing = true;
        await pollAsync();
        await pollAsync();
        outage.IsOngoing = false;
        await pollAsync();
        await pollAsync();
        outage.IsOngoing = true;
        await pollAsync();
    }

    private void AssertTwoOutagesLogged(string workName)
    {
        Assert.Equal(
            [
                (LogLevel.Error, true),
                (LogLevel.Error, false),
                (LogLevel.Information, false),
                (LogLevel.Error, true)
            ],
            _logger.Entries.Select(entry => (entry.Level, entry.Exception is not null)));
        Assert.Equal($"{workName} works again after 2 failures in a row",
            _logger.Entries.Single(entry => entry.Level == LogLevel.Information).Message);
    }

    private async Task EnqueueAsync(string jobType)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new JobScheduler(new UuidV7Generator(), new TestClock()).EnqueueAsync(connection, transaction,
            new NewJob(jobType, new { }, RunAt: DateTimeOffset.UnixEpoch), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private JobRunner CreateRunner(NpgsqlDataSource dataSource, TimeProvider? waitTimeProvider = null) =>
        new(Jobs.DefaultQueue, dataSource, [], new TestClock(), new UuidV7Generator(),
            new JobMetrics(TestMeters.Factory, []),
            _logger.For<JobRunner>())
        {
            WaitTimeProvider = waitTimeProvider ?? TimeProvider.System
        };

    private OutboxDispatcher CreateDispatcher(NpgsqlDataSource dataSource, TimeProvider? waitTimeProvider = null) =>
        new(dataSource, [], DefaultQueueOnly(), new JobScheduler(new UuidV7Generator(), new TestClock()),
            _logger.For<OutboxDispatcher>())
        {
            WaitTimeProvider = waitTimeProvider ?? TimeProvider.System
        };

    private static JobQueues DefaultQueueOnly() => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection([KeyValuePair.Create($"{JobQueues.Section}:{Jobs.DefaultQueue}", (string?)"1")])
        .Build());

    /// <summary>Every use of a disposed data source fails at once, with the same error.</summary>
    private static async Task<NpgsqlDataSource> CreateBrokenDataSourceAsync()
    {
        var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Database=none;Username=none");
        await dataSource.DisposeAsync();
        return dataSource;
    }

    /// <summary>
    /// The test database, which nobody can connect to during the outage. Without a pool, so every poll connects.
    /// </summary>
    private NpgsqlDataSource CreateDataSource(Outage outage)
    {
        var connection = new NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = false };
        var password = connection.Password!; // the test container always sets one
        connection.Password = null;
        var dataSource = new NpgsqlDataSourceBuilder(connection.ConnectionString);
        dataSource.UsePasswordProvider(_ => outage.PasswordUnlessDown(password),
            (_, _) => ValueTask.FromResult(outage.PasswordUnlessDown(password)));
        return dataSource.Build();
    }

    private sealed class FailingHandler : IJobHandler
    {
        public string JobType { get; } = $"test.failing.{Guid.NewGuid():N}";

        public Task HandleAsync(JobExecution job, CancellationToken ct) =>
            throw new InvalidOperationException("The job can't be done.");
    }

    private sealed class Outage
    {
        public bool IsOngoing { get; set; }

        /// <summary>Throws during the outage, which fails the connection attempt.</summary>
        public string PasswordUnlessDown(string password) =>
            IsOngoing ? throw new InvalidOperationException("The database is down.") : password;
    }
}
