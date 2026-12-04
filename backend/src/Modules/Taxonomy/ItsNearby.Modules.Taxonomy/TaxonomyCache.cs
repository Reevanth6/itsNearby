using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// ARC-01.4 (in-process caching, no Redis), DEC-010: the API serves the taxonomy from one in-memory snapshot and
/// reloads it once it is older than <see cref="TaxonomyOptions.CacheSeconds"/>. One reload at a time: requests that
/// arrive during a reload wait for it instead of querying the database too.
/// </summary>
public sealed class TaxonomyCache(ITaxonomySource source, IClock clock, TaxonomyOptions options)
{
    private readonly SemaphoreSlim reloadLock = new(1, 1);
    private CachedSnapshot? current;

    public async Task<TaxonomySnapshot> GetAsync(CancellationToken ct)
    {
        if (FreshSnapshot() is { } fresh) return fresh;
        await reloadLock.WaitAsync(ct);
        try
        {
            // Another request may have reloaded it while this one waited.
            if (FreshSnapshot() is { } reloaded) return reloaded;
            var snapshot = await source.LoadAsync(ct);
            current = new CachedSnapshot(snapshot, clock.UtcNow.AddSeconds(options.CacheSeconds));
            return snapshot;
        }
        finally
        {
            reloadLock.Release();
        }
    }

    private TaxonomySnapshot? FreshSnapshot() =>
        Volatile.Read(ref current) is { } cached && clock.UtcNow < cached.ExpiresAt ? cached.Snapshot : null;

    private sealed record CachedSnapshot(TaxonomySnapshot Snapshot, DateTimeOffset ExpiresAt);
}
