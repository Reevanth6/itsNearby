using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// ARC-01.4 (in-process caching, no Redis), DEC-010: the API serves the taxonomy from one in-memory snapshot and
/// reloads it once it is older than <see cref="TaxonomyOptions.CacheSeconds"/>. One reload at a time: requests that
/// arrive during the first load wait for it; during a later reload they get the last good snapshot straight away, so
/// a hung database stalls only the request that reloads. That one gives up after
/// <see cref="TaxonomyOptions.ReloadTimeoutMs"/> (DEC-025 item 2) or, over a connection that has stopped answering,
/// after the API's command timeout; either way plus Npgsql's cancellation timeout if the cancel isn't confirmed. If a
/// reload fails, the last good snapshot keeps being served and the next try waits
/// <see cref="TaxonomyOptions.ReloadRetrySeconds"/>.
/// </summary>
public sealed class TaxonomyCache(
    ITaxonomySource source, IClock clock, TaxonomyOptions options, ILogger<TaxonomyCache> logger)
{
    private readonly SemaphoreSlim reloadLock = new(1, 1);
    private CachedSnapshot? current;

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
            current = new CachedSnapshot(snapshot, clock.UtcNow.AddSeconds(options.CacheSeconds));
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

    private sealed record CachedSnapshot(TaxonomySnapshot Snapshot, DateTimeOffset ExpiresAt);
}
