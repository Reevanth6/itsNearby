using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// ARC-01.4 (in-process caching, no Redis), DEC-010: the API serves the taxonomy from one in-memory snapshot and
/// reloads it once it is older than <see cref="TaxonomyOptions.CacheSeconds"/>. One reload at a time: requests that
/// arrive during a reload wait for it instead of querying the database too. If a reload fails, the last good
/// snapshot keeps being served and the next try waits <see cref="TaxonomyOptions.ReloadRetrySeconds"/>.
/// </summary>
public sealed class TaxonomyCache(
    ITaxonomySource source, IClock clock, TaxonomyOptions options, ILogger<TaxonomyCache> logger)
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
            var snapshot = await source.LoadAsync(ct);
            current = new CachedSnapshot(snapshot, clock.UtcNow.AddSeconds(options.CacheSeconds));
            return snapshot;
        }
        catch (Exception exception) when (previous is not null && exception is not OperationCanceledException)
        {
            // A database blip must not take browsing down: keep the last good taxonomy and try again shortly.
            logger.LogWarning(exception, "Taxonomy reload failed; serving the previous snapshot");
            current = previous with { ExpiresAt = clock.UtcNow.AddSeconds(options.ReloadRetrySeconds) };
            return previous.Snapshot;
        }
    }

    private TaxonomySnapshot? FreshSnapshot() =>
        Volatile.Read(ref current) is { } cached && clock.UtcNow < cached.ExpiresAt ? cached.Snapshot : null;

    private sealed record CachedSnapshot(TaxonomySnapshot Snapshot, DateTimeOffset ExpiresAt);
}
