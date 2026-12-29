using System.Collections.Concurrent;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.Modules.Trust.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// How the search runs in the hosts (ST-032): the API prepares the vocabulary before it reports ready (ARC-09.3),
/// refuses a local development key outside Development (ARC-08.2), and the worker purges the samples (ARC-04.8).
/// </summary>
public sealed class SearchHostingTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_api_is_ready_once_the_vocabulary_is_prepared()
    {
        using var warmup = Warmup(new FlakyVocabularySource(failures: 0));

        await warmup.StartAsync(CancellationToken.None);
        await warmup.ExecuteTask!.WaitAsync(Timeout);

        Assert.True(warmup.IsReady);
        Assert.Equal("search vocabulary", warmup.Name);
    }

    [Fact]
    public async Task A_vocabulary_that_cannot_load_keeps_the_api_not_ready_and_is_tried_again()
    {
        // The taxonomy can't load (the database is down): not ready, and retried rather than failing searches.
        var source = new FlakyVocabularySource(failures: 1);
        var logger = new RecordingLogger();
        using var warmup = Warmup(source, logger);

        await warmup.StartAsync(CancellationToken.None);
        await source.FirstFailure.WaitAsync(Timeout);
        Assert.False(warmup.IsReady);
        await warmup.ExecuteTask!.WaitAsync(Timeout);

        Assert.True(warmup.IsReady);
        // Nothing else logs a failed first load, so the warning carries the cause.
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.IsType<InvalidOperationException>(warning.Exception);
    }

    [Fact]
    public async Task A_cancelled_read_that_is_not_a_shutdown_is_tried_again_until_the_api_is_ready()
    {
        // A cancellation the warm-up didn't ask for (a timeout token inside the taxonomy read) must not end it: only
        // stopping the host does, or the replica would stay not ready for good (ARC-09.3).
        var source = new FlakyVocabularySource(failures: 1,
            () => new OperationCanceledException("The taxonomy read was cancelled."));
        using var warmup = Warmup(source);

        await warmup.StartAsync(CancellationToken.None);
        await source.FirstFailure.WaitAsync(Timeout);
        Assert.False(warmup.IsReady);
        await warmup.ExecuteTask!.WaitAsync(Timeout);

        Assert.True(warmup.IsReady);
    }

    [Fact]
    public async Task Stopping_while_the_vocabulary_cannot_load_ends_the_warm_up_not_ready()
    {
        var source = new FlakyVocabularySource(failures: int.MaxValue);
        using var warmup = Warmup(source);
        await warmup.StartAsync(CancellationToken.None);
        await source.FirstFailure.WaitAsync(Timeout);

        await warmup.StopAsync(CancellationToken.None);

        Assert.True(warmup.ExecuteTask!.IsCompleted);
        Assert.False(warmup.IsReady);
    }

    [Theory]
    [InlineData("Staging", true)]
    [InlineData("Production", true)]
    [InlineData("Development", false)]
    public async Task A_local_development_signing_key_stops_the_api_outside_development(string environment,
        bool isRefused)
    {
        var options = Options(change => change.StateSigningKey = "local-dev-search-state-key-not-a-secret-0123");
        var guard = new SearchSecretsGuard(new TestHostEnvironment(environment), options);

        var start = () => guard.StartAsync(CancellationToken.None);

        if (isRefused) await Assert.ThrowsAsync<InvalidOperationException>(start);
        else await start();
        await guard.StopAsync(CancellationToken.None);
    }

    [Fact]
    public void The_api_registers_the_search_its_warm_up_as_the_readiness_check_and_the_secrets_guard()
    {
        var services = new ServiceCollection().AddLogging()
            .AddSingleton<ISearchVocabularySource>(new FlakyVocabularySource(failures: 0))
            .AddSingleton<IDbConnectionFactory>(new NpgsqlConnectionFactory(null!))
            .AddSingleton<IIdGenerator, UuidV7Generator>().AddSingleton<IClock>(new SettableClock())
            .AddSingleton<IFeatureFlags>(new TestFlags())
            .AddSingleton<IBranchCardSource>(new TestBranchCards())
            .AddSingleton<IRentalCardSource>(new TestRentalCards())
            .AddSingleton<ISeriousReports>(new TestSeriousReports())
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment("Development"));

        new SearchModule().RegisterServices(services, Configuration(("Search:StateSigningKey", TestStateKey),
            ("Search:Paging:DefaultLimit", "10")));
        using var provider = services.BuildServiceProvider();

        Assert.IsType<SearchService>(provider.GetRequiredService<ISearchService>());
        Assert.Equal(10, provider.GetRequiredService<SearchOptions>().Paging.DefaultLimit);
        Assert.NotNull(provider.GetRequiredService<SearchRequestReader>());
        var readiness = Assert.Single(provider.GetServices<IReadinessCheck>());
        var hosted = provider.GetServices<IHostedService>().ToList();
        Assert.Contains(hosted, service => ReferenceEquals(service, readiness));
        Assert.Contains(hosted, service => service is SearchSecretsGuard);
    }

    [Fact]
    public void The_api_refuses_to_start_without_a_strong_signing_key()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new SearchModule().RegisterServices(new ServiceCollection(), Configuration()));

        Assert.StartsWith("Search:StateSigningKey", error.Message);
    }

    [Fact]
    public void The_worker_registers_the_hourly_purge_of_interpretation_samples()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SettableClock());

        SearchModule.RegisterRetention(services, Configuration(("Search:Retention:QueryInterpretationDays", "14")));
        using var provider = services.BuildServiceProvider();

        Assert.Equal(14, provider.GetRequiredService<SearchRetentionOptions>().QueryInterpretationDays);
        Assert.Contains(provider.GetServices<RecurringJob>(), job => job == SearchRetentionCleanup.Schedule);
        Assert.Equal(SearchRetentionCleanup.JobTypeName,
            Assert.Single(provider.GetServices<IJobHandler>()).JobType);
        Assert.Throws<InvalidOperationException>(() => SearchModule.RegisterRetention(new ServiceCollection(),
            Configuration(("Search:Retention:QueryInterpretationDays", "0"))));
    }

    private static QueryVocabularyWarmup Warmup(ISearchVocabularySource source,
        ILogger<QueryVocabularyWarmup>? logger = null) =>
        new(new QueryVocabularyCache(source, NullLogger<QueryVocabularyCache>.Instance),
            Options(change => change.WarmupRetrySeconds = 1), logger ?? NullLogger<QueryVocabularyWarmup>.Instance);

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(
            settings.Select(setting => new KeyValuePair<string, string?>(setting.Key, setting.Value))).Build();

    private sealed class RecordingLogger : ILogger<QueryVocabularyWarmup>
    {
        private readonly ConcurrentQueue<(LogLevel Level, Exception? Exception)> entries = new();

        public List<(LogLevel Level, Exception? Exception)> Entries => [.. entries];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => entries.Enqueue((logLevel, exception));
    }

    /// <summary>Fails the first reads, as a taxonomy that can't load does, then serves the test vocabulary.</summary>
    private sealed class FlakyVocabularySource(int failures, Func<Exception>? createFailure = null)
        : ISearchVocabularySource
    {
        private readonly TaskCompletionSource firstFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int reads;

        public Task FirstFailure => firstFailure.Task;

        public Task<SearchVocabulary> GetAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref reads) > failures) return Task.FromResult(TestVocabulary.Source);
            firstFailure.TrySetResult();
            throw createFailure?.Invoke() ?? new InvalidOperationException("The taxonomy could not be loaded.");
        }
    }
}
