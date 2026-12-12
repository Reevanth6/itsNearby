using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Taxonomy's search vocabulary prepared for query understanding (<see cref="QueryVocabulary"/>), one per API
/// process. Preparing it is too slow for a request (ST-031 measured about 300 ms and 24 MB for the launch catalog
/// and gazetteer, 4,700 terms), so a new taxonomy snapshot is prepared once, in the background, and queries keep
/// the previous vocabulary until it is ready. Only the first queries after startup wait, all for one preparation.
/// </summary>
/// <remarks>
/// Concurrency (CS-43, CS-44): a query reads one reference. The lock only guards starting a preparation and
/// publishing its result, never preparing or awaiting. A query whose snapshot isn't ready asks for the snapshot again
/// and prepares that one, so a query that read a snapshot a reload has since replaced starts nothing older, at
/// startup too. A result is published if its preparation is the latest started, or if nothing is ready yet, so at
/// startup an older vocabulary serves until the newer one is ready, even if the newer one fails. A published
/// vocabulary is never removed, so an older one finishing late never replaces a newer one that is ready. A failed
/// preparation is logged and not retried until the taxonomy reloads: preparing is pure computation, so it would fail
/// again. Replicas prepare their own and may disagree for up to <c>Taxonomy:CacheSeconds</c> after a taxonomy edit,
/// as category search does (CS-46).
/// </remarks>
public sealed class QueryVocabularyCache(
    ISearchVocabularySource vocabularySource, ILogger<QueryVocabularyCache> logger)
{
    private readonly Lock preparationLock = new();
    private QueryVocabulary? latestReady;
    private Preparation? latestStarted;

    /// <summary>How a vocabulary is prepared. Tests replace it to count preparations or hold one.</summary>
    internal Func<SearchVocabulary, QueryVocabulary> Prepare { private get; init; } =
        source => new QueryVocabulary(source);

    /// <summary>
    /// The newest vocabulary that is ready, at once: for work that follows a search, which has waited for one. Unlike
    /// <see cref="GetAsync"/> it never reads the taxonomy, so it can't wait for a database connection.
    /// </summary>
    /// <exception cref="InvalidOperationException">None has been ready yet.</exception>
    public QueryVocabulary Latest => Volatile.Read(ref latestReady)
        ?? throw new InvalidOperationException("No query vocabulary has been prepared yet.");

    public async Task<QueryVocabulary> GetAsync(CancellationToken ct)
    {
        var source = await vocabularySource.GetAsync(ct);
        var ready = Volatile.Read(ref latestReady);
        if (ready is not null && ReferenceEquals(ready.Source, source)) return ready;
        // The snapshot current now: this query may have read one that a reload has replaced since.
        var preparation = PreparationOf(await vocabularySource.GetAsync(ct));
        return ready ?? await preparation.WaitAsync(ct);
    }

    private Task<QueryVocabulary> PreparationOf(SearchVocabulary source)
    {
        lock (preparationLock)
        {
            if (latestStarted is { } latest && ReferenceEquals(latest.Source, source)) return latest.Vocabulary;
            var preparation = new Preparation(source, PrepareAndPublish);
            latestStarted = preparation;
            preparation.Vocabulary.Start(TaskScheduler.Default);
            // Queries keeping the previous vocabulary never await a reload's preparation: its failure, logged when
            // it happens, is observed here so it doesn't surface again as an unobserved task exception (CS-17).
            preparation.Vocabulary.ContinueWith(static failed => failed.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return preparation.Vocabulary;
        }
    }

    private QueryVocabulary PrepareAndPublish(Preparation preparation)
    {
        QueryVocabulary vocabulary;
        try
        {
            vocabulary = Prepare(preparation.Source);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Preparing the query vocabulary failed; queries keep the previous one");
            throw;
        }
        lock (preparationLock)
        {
            if (ReferenceEquals(latestStarted, preparation) || latestReady is null)
                Volatile.Write(ref latestReady, vocabulary);
        }
        return vocabulary;
    }

    /// <summary>One snapshot's preparation. It publishes before it completes, so awaiting it sees the result.</summary>
    private sealed class Preparation
    {
        public Preparation(SearchVocabulary source, Func<Preparation, QueryVocabulary> prepareAndPublish)
        {
            Source = source;
            Vocabulary = new Task<QueryVocabulary>(() => prepareAndPublish(this));
        }

        public SearchVocabulary Source { get; }

        public Task<QueryVocabulary> Vocabulary { get; }
    }
}
