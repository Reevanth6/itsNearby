using ItsNearby.Modules.Taxonomy;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.UnitTests;

/// <summary>
/// ARC-01.4, DEC-010: one in-memory taxonomy snapshot, reloaded after its TTL, one reload at a time; its age is the
/// <c>taxonomy_snapshot_age_seconds</c> gauge (ST-034, ST-082).
/// </summary>
public sealed class TaxonomyCacheTests : IDisposable
{
    private readonly ManualClock clock = new();
    private readonly CountingSource source = new();
    private readonly MetricCapture metrics = new();

    public void Dispose() => metrics.Dispose();

    private double[] SnapshotAge() =>
        metrics.Observe(TaxonomyCache.SnapshotAgeGauge).Select(measurement => measurement.Value).ToArray();

    [Fact]
    public async Task The_snapshot_age_grows_while_reloads_fail_and_restarts_after_one_succeeds()
    {
        // ST-034: a process whose reloads keep failing serves an old taxonomy; its age shows it, not only its log.
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300, ReloadRetrySeconds = 30 });
        var beforeFirstLoad = SnapshotAge();
        await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Failure = new InvalidOperationException("database down");
        await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(30));
        await cache.GetAsync(CancellationToken.None);
        var duringOutage = SnapshotAge();
        source.Failure = null;
        clock.Advance(TimeSpan.FromSeconds(30));
        await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.Empty(beforeFirstLoad);
        Assert.Equal([330d], duringOutage);
        Assert.Equal([5d], SnapshotAge());
    }

    [Fact]
    public async Task The_snapshot_is_reused_until_it_expires_then_reloaded()
    {
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300 });

        var first = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(299));
        var reused = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        var reloaded = await cache.GetAsync(CancellationToken.None);

        Assert.Same(first, reused);
        Assert.NotSame(first, reloaded);
        Assert.Equal(2, source.Loads);
    }

    [Fact]
    public async Task Requests_during_the_first_load_wait_for_it_instead_of_loading_again()
    {
        var cache = CacheWith(new TaxonomyOptions());
        source.Gate = new TaskCompletionSource();

        var loading = cache.GetAsync(CancellationToken.None);
        var waiting = cache.GetAsync(CancellationToken.None);
        source.Gate.SetResult();

        Assert.Same(await loading, await waiting);
        Assert.Equal(1, source.Loads);
    }

    [Fact]
    public async Task A_failed_first_load_is_reported_and_the_next_request_tries_again()
    {
        var cache = CacheWith(new TaxonomyOptions());
        source.Failure = new InvalidOperationException("database down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(CancellationToken.None));
        source.Failure = null;
        await cache.GetAsync(CancellationToken.None);

        Assert.Equal(2, source.Loads);
    }

    [Fact]
    public async Task A_failed_reload_keeps_serving_the_last_good_snapshot_and_retries_later()
    {
        // A database blip must not turn every taxonomy request into a 500 (DEC-010).
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300, ReloadRetrySeconds = 30 });
        var good = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Failure = new InvalidOperationException("database down");

        var duringOutage = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(29));
        var beforeRetry = await cache.GetAsync(CancellationToken.None);
        source.Failure = null;
        clock.Advance(TimeSpan.FromSeconds(1));
        var afterRetry = await cache.GetAsync(CancellationToken.None);

        Assert.Same(good, duringOutage);
        Assert.Same(good, beforeRetry); // no new try before ReloadRetrySeconds
        Assert.NotSame(good, afterRetry);
        Assert.Equal(3, source.Loads);
    }

    [Fact]
    public async Task During_a_reload_other_requests_get_the_last_good_snapshot_without_waiting()
    {
        // A hung database stalls only the request that reloads, not browsing (DEC-010).
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300 });
        var good = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Gate = new TaskCompletionSource();

        var reloading = cache.GetAsync(CancellationToken.None);
        var meanwhile = cache.GetAsync(CancellationToken.None);

        Assert.True(meanwhile.IsCompleted); // answered while the reload is still held at the gate
        Assert.Same(good, await meanwhile);
        source.Gate.SetResult();
        Assert.NotSame(good, await reloading);
        Assert.Equal(2, source.Loads);
    }

    [Fact]
    public async Task A_reload_the_caller_cancelled_is_not_an_outage_and_the_next_request_reloads_at_once()
    {
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300, ReloadRetrySeconds = 30 });
        var good = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Gate = new TaskCompletionSource();
        using var caller = new CancellationTokenSource();

        var reloading = cache.GetAsync(caller.Token);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reloading);
        source.Gate = null;
        var next = await cache.GetAsync(CancellationToken.None);

        Assert.NotSame(good, next); // no ReloadRetrySeconds pause: nothing failed
        Assert.Equal(3, source.Loads);
    }

    [Fact]
    public async Task A_cancellation_the_caller_did_not_ask_for_is_an_outage_and_the_last_good_snapshot_is_served()
    {
        // Nobody cancelled the request, so a cancellation from inside the load is an outage like any other.
        var cache = CacheWith(new TaxonomyOptions { CacheSeconds = 300 });
        var good = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Failure = new TaskCanceledException("cancelled inside the load");

        Assert.Same(good, await cache.GetAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_reload_that_takes_too_long_is_stopped_and_the_last_good_snapshot_is_served()
    {
        // DEC-025 item 2: the request that reloads, such as a search, doesn't wait for a busy database to recover.
        var cache = CacheWith(
            new TaxonomyOptions { CacheSeconds = 300, ReloadRetrySeconds = 30, ReloadTimeoutMs = 50 });
        var good = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(300));
        source.Gate = new TaskCompletionSource(); // never opened

        var served = await cache.GetAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(20));
        source.Gate = null; // the database answers again
        clock.Advance(TimeSpan.FromSeconds(29));
        var beforeRetry = await cache.GetAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        var afterRetry = await cache.GetAsync(CancellationToken.None);

        Assert.Same(good, served);
        Assert.Same(good, beforeRetry); // no new try before ReloadRetrySeconds
        Assert.NotSame(good, afterRetry); // the stopped reload released its lock (CS-48)
        Assert.Equal(3, source.Loads);
    }

    [Fact]
    public async Task The_first_load_may_take_longer_than_a_reload()
    {
        // There is no snapshot to serve in its place.
        var cache = CacheWith(new TaxonomyOptions { ReloadTimeoutMs = 1 });
        source.Gate = new TaskCompletionSource();

        var loading = cache.GetAsync(CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        source.Gate.SetResult();
        var loaded = await loading;

        Assert.Same(loaded, await cache.GetAsync(CancellationToken.None));
        Assert.Equal(1, source.Loads);
    }

    [Fact]
    public async Task Search_gets_the_cached_snapshots_vocabulary() // ST-031, ARC-01.4
    {
        var cache = CacheWith(new TaxonomyOptions());
        var vocabularySource = new TaxonomySearchVocabulary(cache);

        var vocabulary = await vocabularySource.GetAsync(CancellationToken.None);

        Assert.Same((await cache.GetAsync(CancellationToken.None)).SearchVocabulary, vocabulary);
        Assert.Same(vocabulary, await vocabularySource.GetAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(0, 30, 2000, 0.3)]
    [InlineData(300, 0, 2000, 0.3)]
    [InlineData(300, 30, 0, 0.3)]
    [InlineData(300, 30, 2000, 0)]
    [InlineData(300, 30, 2000, 1.5)]
    public void Unusable_settings_stop_startup(int cacheSeconds, int reloadRetrySeconds, int reloadTimeoutMs,
        double misspellingThreshold)
    {
        var options = new TaxonomyOptions
        {
            CacheSeconds = cacheSeconds,
            ReloadRetrySeconds = reloadRetrySeconds,
            ReloadTimeoutMs = reloadTimeoutMs,
            MisspellingThreshold = misspellingThreshold
        };

        Assert.Throws<InvalidOperationException>(options.EnsureValid);
    }

    [Fact]
    public void The_build_defaults_are_valid()
    {
        new TaxonomyOptions().EnsureValid();
        new TaxonomyOptions { MisspellingThreshold = 1 }.EnsureValid();
    }

    private TaxonomyCache CacheWith(TaxonomyOptions options) =>
        new(source, clock, options, metrics.Factory, NullLogger<TaxonomyCache>.Instance);

    private sealed class ManualClock : IClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan duration) => UtcNow += duration;
    }

    private sealed class CountingSource : ITaxonomySource
    {
        public int Loads { get; private set; }
        public TaskCompletionSource? Gate { get; set; }
        public Exception? Failure { get; set; }

        public async Task<TaxonomySnapshot> LoadAsync(CancellationToken ct)
        {
            Loads++;
            if (Gate is not null) await Gate.Task.WaitAsync(ct);
            if (Failure is not null) throw Failure;
            var defaultProfile = new ProfileRow
            {
                TypicalLocationType = "STOREFRONT",
                AllowedLocationTypes = ["STOREFRONT"],
                AllowedPriceTypes = [],
                RequiredCredential = "NONE",
                IsStockTracked = false,
                IsRestricted = false,
                IsDirectoryOnly = false,
                AreReviewsEnabled = true,
                ReviewDimensions = [],
                ArePromotionsAllowed = true,
                AreBatchesAllowed = false,
                IsClosedToBusinesses = false
            };
            FreshnessRow[] defaultFreshness =
            [
                new(null, "PRICE", TimeSpan.FromDays(30)), new(null, "STOCK", TimeSpan.FromHours(72)),
                new(null, "SERVICE_DETAILS", TimeSpan.FromDays(90)),
                new(null, "AVAILABILITY", TimeSpan.FromDays(5))
            ];
            return TaxonomySnapshot.Build(new TaxonomyRows([], [], [], [defaultProfile], [], [], [], defaultFreshness),
                misspellingThreshold: 0.3);
        }
    }
}
