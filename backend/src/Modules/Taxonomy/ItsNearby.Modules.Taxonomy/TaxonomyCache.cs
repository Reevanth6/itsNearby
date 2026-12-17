using System.Diagnostics.Metrics;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// ARC-01.4 (in-process caching, no Redis), DEC-010: the API serves the taxonomy from one in-memory snapshot and
/// reloads it once it is older than <see cref="TaxonomyOptions.CacheSeconds"/>. One reload at a time: requests that
/// arrive during the first load wait for it; during a later reload they get the last good snapshot straight away, so
/// a hung database stalls only the request that reloads. That one gives up after
/// <see cref="TaxonomyOptions.ReloadTimeoutMs"/> (DEC-025 item 2), or later over a connection or a server that has
/// stopped answering (developer notes, "A pooled connection that has stopped answering"). If a reload fails, the last
/// good snapshot keeps being served and the next try waits <see cref="TaxonomyOptions.ReloadRetrySeconds"/>.
/// <c>taxonomy_snapshot_age_seconds</c> (ST-034, ST-082) says how old the snapshot each API process serves is, so a
/// process whose reloads keep failing is seen, not only logged; its callback reads the snapshot's time, never the
/// database. Nothing is reported before the first load.
/// </summary>
public sealed class TaxonomyCache
{
    public const string MeterName = "ItsNearby.Taxonomy";
    public const string SnapshotAgeGauge = "taxonomy_snapshot_age_seconds";

    private readonly ITaxonomySource source;
    private readonly IClock clock;
    private readonly TaxonomyOptions options;
    private readonly ILogger<TaxonomyCache> logger;
    private readonly SemaphoreSlim reloadLock = new(1, 1);
    private CachedSnapshot? current;

    public TaxonomyCache(ITaxonomySource source, IClock clock, TaxonomyOptions options, IMeterFactory meters,
        ILogger<TaxonomyCache> logger)
    {
        this.source = source;
        this.clock = clock;
        this.options = options;
        this.logger = logger;
        meters.Create(MeterName).CreateObservableGauge(SnapshotAgeGauge, ObserveSnapshotAge, "s",
            "Age of the taxonomy snapshot this API process serves (ST-034).");
    }

    public async Task<TaxonomySnapshot> GetAsync(CancellationToken ct)
    {
        var cached = Volatile.Read(ref current);
        if (cached is null)
        {
            await reloadLock.WaitAsync(ct);
        }
        else
        {
            if (clock.UtcNow < cached.ExpiresAt) return cached.Snapshot;
            // Another request is reloading: keep serving the last good snapshot rather than wait for it.
            if (!await reloadLock.WaitAsync(0, ct)) return cached.Snapshot;
        }
        try
        {
            // Another request may have reloaded it since this one looked.
            return FreshSnapshot() ?? await ReloadAsync(ct);
        }
        finally
        {
            reloadLock.Release();
        }
    }

    private async Task<TaxonomySnapshot> ReloadAsync(CancellationToken ct)
    {
        var previous = current;
        try
        {
            var snapshot = previous is null
                ? await source.LoadAsync(ct)
                : await TimeLimit.RunAsync("Reloading the taxonomy", options.ReloadTimeoutMs, source.LoadAsync, ct);
            var loadedAt = clock.UtcNow;
            current = new CachedSnapshot(snapshot, loadedAt.AddSeconds(options.CacheSeconds), loadedAt);
            return snapshot;
        }
        catch (Exception exception) when (previous is not null && !ct.IsCancellationRequested)
        {
            // A database blip must not take browsing down: keep the last good taxonomy and try again shortly. Only the
            // caller's own cancellation propagates; a reload that took too long is an outage too.
            logger.LogWarning(exception, "Taxonomy reload failed; serving the previous snapshot");
            current = previous with { ExpiresAt = clock.UtcNow.AddSeconds(options.ReloadRetrySeconds) };
            return previous.Snapshot;
        }
    }

    private TaxonomySnapshot? FreshSnapshot() =>
        Volatile.Read(ref current) is { } cached && clock.UtcNow < cached.ExpiresAt ? cached.Snapshot : null;

    private IEnumerable<Measurement<double>> ObserveSnapshotAge() =>
        Volatile.Read(ref current) is { } cached
            ? [new Measurement<double>((clock.UtcNow - cached.LoadedAt).TotalSeconds)]
            : [];

    private sealed record CachedSnapshot(TaxonomySnapshot Snapshot, DateTimeOffset ExpiresAt, DateTimeOffset LoadedAt);
}
