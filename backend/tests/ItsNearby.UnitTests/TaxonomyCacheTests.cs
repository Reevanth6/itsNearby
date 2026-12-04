using ItsNearby.Modules.Taxonomy;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>ARC-01.4, DEC-010: one in-memory taxonomy snapshot, reloaded after its TTL, one reload at a time.</summary>
public sealed class TaxonomyCacheTests
{
    private readonly ManualClock clock = new();
    private readonly CountingSource source = new();

    [Fact]
    public async Task The_snapshot_is_reused_until_it_expires_then_reloaded()
    {
        var cache = new TaxonomyCache(source, clock, new TaxonomyOptions { CacheSeconds = 300 });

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
    public async Task Requests_during_a_reload_wait_for_it_instead_of_loading_again()
    {
        var cache = new TaxonomyCache(source, clock, new TaxonomyOptions());
        source.Gate = new TaskCompletionSource();

        var loading = cache.GetAsync(CancellationToken.None);
        var waiting = cache.GetAsync(CancellationToken.None);
        source.Gate.SetResult();

        Assert.Same(await loading, await waiting);
        Assert.Equal(1, source.Loads);
    }

    [Fact]
    public async Task A_failed_load_is_reported_and_the_next_request_tries_again()
    {
        var cache = new TaxonomyCache(source, clock, new TaxonomyOptions());
        source.Failure = new InvalidOperationException("database down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync(CancellationToken.None));
        source.Failure = null;
        await cache.GetAsync(CancellationToken.None);

        Assert.Equal(2, source.Loads);
    }

    [Theory]
    [InlineData(0, 0.3)]
    [InlineData(300, 0)]
    [InlineData(300, 1.5)]
    public void Unusable_settings_stop_startup(int cacheSeconds, double misspellingThreshold)
    {
        var options = new TaxonomyOptions { CacheSeconds = cacheSeconds, MisspellingThreshold = misspellingThreshold };

        Assert.Throws<InvalidOperationException>(options.EnsureValid);
    }

    [Fact]
    public void The_build_defaults_are_valid()
    {
        new TaxonomyOptions().EnsureValid();
        new TaxonomyOptions { MisspellingThreshold = 1 }.EnsureValid();
    }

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
            if (Gate is not null) await Gate.Task;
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
                ArePromotionsAllowed = true
            };
            return TaxonomySnapshot.Build(new TaxonomyRows([], [], [], [defaultProfile], []),
                misspellingThreshold: 0.3);
        }
    }
}
