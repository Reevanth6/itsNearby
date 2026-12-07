using System.Collections.Concurrent;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Logging;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// The prepared vocabulary (ST-031, CS-43, CS-48): once per taxonomy snapshot, in the background after startup, with
/// each race forced by holding a preparation or a snapshot read at a gate.
/// </summary>
public sealed class QueryVocabularyCacheTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly SearchVocabulary nextTaxonomy = new(Source.Categories.Take(1).ToList(), [], []);
    private readonly GatedVocabularySource source = new() { Current = Source };
    private readonly Preparations preparations = new();
    private readonly RecordingLogger logger = new();

    [Fact]
    public async Task One_snapshot_is_prepared_once()
    {
        var cache = NewCache();

        var first = await cache.GetAsync(CancellationToken.None);
        var second = await cache.GetAsync(CancellationToken.None);

        Assert.Same(first, second);
        Assert.Same(Source, first.Source);
        Assert.Equal(1, preparations.Count(Source));
    }

    [Fact]
    public async Task Queries_at_startup_wait_for_one_shared_preparation()
    {
        var cache = NewCache();
        preparations.Hold(Source);

        var firstQuery = cache.GetAsync(CancellationToken.None);
        var secondQuery = cache.GetAsync(CancellationToken.None);
        await preparations.Started(Source).WaitAsync(Timeout);
        Assert.False(firstQuery.IsCompleted || secondQuery.IsCompleted);
        preparations.Release(Source);

        Assert.Same(await firstQuery.WaitAsync(Timeout), await secondQuery.WaitAsync(Timeout));
        Assert.Equal(1, preparations.Count(Source));
    }

    [Fact]
    public async Task After_a_reload_queries_keep_the_previous_vocabulary_until_the_new_one_is_ready()
    {
        var cache = NewCache();
        var previous = await cache.GetAsync(CancellationToken.None);
        source.Current = nextTaxonomy;
        preparations.Hold(nextTaxonomy);

        var duringPreparation = await cache.GetAsync(CancellationToken.None);
        await preparations.Started(nextTaxonomy).WaitAsync(Timeout);
        var stillPreparing = await cache.GetAsync(CancellationToken.None);
        preparations.Release(nextTaxonomy);
        var reloaded = await PreparedFromAsync(cache, nextTaxonomy);

        Assert.Same(previous, duringPreparation);
        Assert.Same(previous, stillPreparing);
        Assert.Same(reloaded, await cache.GetAsync(CancellationToken.None));
        Assert.Equal(1, preparations.Count(nextTaxonomy));
    }

    [Fact]
    public async Task A_query_holding_an_older_snapshot_never_brings_the_older_vocabulary_back()
    {
        var cache = NewCache();
        var previous = await cache.GetAsync(CancellationToken.None);
        source.HoldNextRead();
        var staleQuery = cache.GetAsync(CancellationToken.None); // has read the old snapshot, held before it returns
        await source.ReadHeld.WaitAsync(Timeout);
        source.Current = nextTaxonomy;
        var reloaded = await PreparedFromAsync(cache, nextTaxonomy);

        source.ReleaseHeldRead();

        Assert.Same(reloaded, await staleQuery.WaitAsync(Timeout));
        Assert.Same(reloaded, await cache.GetAsync(CancellationToken.None));
        Assert.Equal(1, preparations.Count(Source));
        Assert.NotSame(previous, reloaded);
    }

    [Fact]
    public async Task At_startup_a_query_holding_an_older_snapshot_joins_the_newer_preparation()
    {
        var cache = NewCache();
        preparations.Hold(Source);
        var firstQuery = cache.GetAsync(CancellationToken.None);
        await preparations.Started(Source).WaitAsync(Timeout);
        source.HoldNextRead();
        var staleQuery = cache.GetAsync(CancellationToken.None); // has read the first snapshot, held
        await source.ReadHeld.WaitAsync(Timeout);
        source.Current = nextTaxonomy; // the taxonomy reloads before any vocabulary is ready
        preparations.Hold(nextTaxonomy);
        var newerQuery = cache.GetAsync(CancellationToken.None);
        await preparations.Started(nextTaxonomy).WaitAsync(Timeout);

        source.ReleaseHeldRead();
        preparations.Release(nextTaxonomy);
        preparations.Release(Source);

        var newer = await newerQuery.WaitAsync(Timeout);
        Assert.Same(newer, await staleQuery.WaitAsync(Timeout));
        Assert.Same(Source, (await firstQuery.WaitAsync(Timeout)).Source);
        Assert.Same(nextTaxonomy, newer.Source);
        Assert.Equal((1, 1), (preparations.Count(Source), preparations.Count(nextTaxonomy)));
        Assert.Same(newer, await cache.GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_cancelled_startup_query_leaves_the_shared_preparation_to_the_others()
    {
        var cache = NewCache();
        preparations.Hold(Source);
        using var cancellation = new CancellationTokenSource();
        var cancelledQuery = cache.GetAsync(cancellation.Token);
        var otherQuery = cache.GetAsync(CancellationToken.None);
        await preparations.Started(Source).WaitAsync(Timeout);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledQuery.WaitAsync(Timeout));
        preparations.Release(Source);

        Assert.Same(Source, (await otherQuery.WaitAsync(Timeout)).Source);
        Assert.Equal(1, preparations.Count(Source));
    }

    [Fact]
    public async Task An_older_preparation_finishing_late_never_replaces_a_newer_one()
    {
        var cache = NewCache();
        preparations.Hold(Source);
        var startupQuery = cache.GetAsync(CancellationToken.None);
        await preparations.Started(Source).WaitAsync(Timeout);
        source.Current = nextTaxonomy; // the taxonomy reloads while the first snapshot is still being prepared
        var newer = await cache.GetAsync(CancellationToken.None);

        preparations.Release(Source);
        var older = await startupQuery.WaitAsync(Timeout);

        Assert.Same(Source, older.Source); // the startup query is answered from its own snapshot
        Assert.Same(nextTaxonomy, newer.Source);
        Assert.Same(newer, await cache.GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_failed_preparation_is_logged_and_a_startup_query_fails()
    {
        var cache = NewCache();
        preparations.Fail(Source);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(CancellationToken.None));

        Assert.Equal("broken vocabulary", error.Message);
        Assert.Equal(["Error: Preparing the query vocabulary failed; queries keep the previous one"], logger.Messages);
    }

    [Fact]
    public async Task After_a_failed_preparation_queries_keep_the_previous_vocabulary()
    {
        var cache = NewCache();
        var previous = await cache.GetAsync(CancellationToken.None);
        source.Current = nextTaxonomy;
        preparations.Fail(nextTaxonomy);

        Assert.Same(previous, await cache.GetAsync(CancellationToken.None));
        await preparations.Started(nextTaxonomy).WaitAsync(Timeout);
        await logger.Logged.WaitAsync(Timeout);

        Assert.Same(previous, await cache.GetAsync(CancellationToken.None)); // not prepared again until a reload
        Assert.Equal(1, preparations.Count(nextTaxonomy));
    }

    public void Dispose() => preparations.Dispose();

    private QueryVocabularyCache NewCache() => new(source, logger) { Prepare = preparations.Prepare };

    /// <summary>Asks until the background preparation of <paramref name="snapshot"/> is published.</summary>
    private static async Task<QueryVocabulary> PreparedFromAsync(QueryVocabularyCache cache, SearchVocabulary snapshot)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            var vocabulary = await cache.GetAsync(timeout.Token);
            if (ReferenceEquals(vocabulary.Source, snapshot)) return vocabulary;
            await Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token);
        }
    }

    /// <summary>The taxonomy's current snapshot; one read can be held after it has read the snapshot.</summary>
    private sealed class GatedVocabularySource : ISearchVocabularySource
    {
        private readonly TaskCompletionSource readHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource heldReadReleased =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int isNextReadHeld;

        public required SearchVocabulary Current { get; set; }

        public Task ReadHeld => readHeld.Task;

        public void HoldNextRead() => Volatile.Write(ref isNextReadHeld, 1);

        public void ReleaseHeldRead() => heldReadReleased.SetResult();

        public async Task<SearchVocabulary> GetAsync(CancellationToken ct)
        {
            var snapshot = Current;
            if (Interlocked.Exchange(ref isNextReadHeld, 0) == 0) return snapshot;
            readHeld.SetResult();
            await heldReadReleased.Task.WaitAsync(ct);
            return snapshot;
        }
    }

    /// <summary>Counts each snapshot's preparations; one can be held at a gate or made to fail.</summary>
    private sealed class Preparations : IDisposable
    {
        private readonly ConcurrentDictionary<SearchVocabulary, int> counts = new(ReferenceEqualityComparer.Instance);
        private readonly ConcurrentDictionary<SearchVocabulary, TaskCompletionSource> started =
            new(ReferenceEqualityComparer.Instance);
        private readonly ConcurrentDictionary<SearchVocabulary, ManualResetEventSlim> gates =
            new(ReferenceEqualityComparer.Instance);
        private readonly ConcurrentDictionary<SearchVocabulary, bool> failing = new(ReferenceEqualityComparer.Instance);

        public int Count(SearchVocabulary snapshot) => counts.GetValueOrDefault(snapshot);

        public Task Started(SearchVocabulary snapshot) => StartedSignal(snapshot).Task;

        public void Hold(SearchVocabulary snapshot) => gates[snapshot] = new ManualResetEventSlim();

        public void Release(SearchVocabulary snapshot) => gates[snapshot].Set();

        public void Fail(SearchVocabulary snapshot) => failing[snapshot] = true;

        public void Dispose()
        {
            foreach (var gate in gates.Values) gate.Dispose();
        }

        public QueryVocabulary Prepare(SearchVocabulary snapshot)
        {
            counts.AddOrUpdate(snapshot, 1, (_, count) => count + 1);
            StartedSignal(snapshot).TrySetResult();
            if (gates.TryGetValue(snapshot, out var gate) && !gate.Wait(Timeout))
                throw new TimeoutException("The test never released the preparation.");
            if (failing.ContainsKey(snapshot)) throw new InvalidOperationException("broken vocabulary");
            return new QueryVocabulary(snapshot);
        }

        private TaskCompletionSource StartedSignal(SearchVocabulary snapshot) =>
            started.GetOrAdd(snapshot,
                _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private sealed class RecordingLogger : ILogger<QueryVocabularyCache>
    {
        private readonly ConcurrentQueue<string> messages = new();
        private readonly TaskCompletionSource logged = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string> Messages => [.. messages];

        public Task Logged => logged.Task;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            messages.Enqueue($"{logLevel}: {formatter(state, exception)}");
            logged.TrySetResult();
        }
    }
}
