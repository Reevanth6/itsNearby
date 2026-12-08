using ItsNearby.Infrastructure;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Prepares the query vocabulary when the API starts (ST-031 review): preparing takes about 300 ms on the seed, so
/// without this the first searches after a deploy would wait for it. The API reports not ready (ARC-09.3) until the
/// vocabulary is prepared, rather than surfacing failures as failed searches: a taxonomy that can't load is read
/// again every <see cref="SearchOptions.WarmupRetrySeconds"/>; a snapshot whose preparation failed is prepared again
/// only when the taxonomy next reloads (<c>Taxonomy:CacheSeconds</c>). Once ready it stays ready:
/// later reloads are prepared in the background while queries keep the previous vocabulary (QueryVocabularyCache).
/// </summary>
internal sealed class QueryVocabularyWarmup(
    QueryVocabularyCache vocabularies, SearchOptions options, ILogger<QueryVocabularyWarmup> logger)
    : BackgroundService, IReadinessCheck
{
    private volatile bool isReady;

    public string Name => "search vocabulary";

    public bool IsReady => isReady;

    /// <summary>Stopping the host cancels the preparation or the wait between tries, which ends the warm-up.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!await TryPrepareAsync(stoppingToken))
            await Task.Delay(TimeSpan.FromSeconds(options.WarmupRetrySeconds), stoppingToken);
        isReady = true;
    }

    private async Task<bool> TryPrepareAsync(CancellationToken ct)
    {
        try
        {
            await vocabularies.GetAsync(ct);
            return true;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // The taxonomy logs a failed load only when it has a previous snapshot, so at startup this is the only
            // log of a load failure (a failed preparation is also logged by QueryVocabularyCache).
            logger.LogWarning(exception, "Search vocabulary not prepared; retrying in {RetrySeconds} s",
                options.WarmupRetrySeconds);
            return false;
        }
    }
}
