using System.Globalization;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// ENG-02, DEC-020: a signed-in user's answered first-page search with typed text goes to their history in
/// Engagement, with the locality and filters as sent (API-20.1 names), so a client can run it again; never the
/// coordinates (03 §3.7). Later pages, replays and category browses are the same search or no typed search. Recording
/// is best effort: the search has been answered, so a failure, or a write slower than
/// <see cref="SearchOptions.HistoryRecordTimeoutMs"/>, is logged and the answer stands.
/// </summary>
internal sealed class SearchHistoryRecorder(
    ISearchHistory history, SearchOptions options, ILogger<SearchHistoryRecorder> logger)
{
    public async Task RecordAsync(Guid userId, SearchParameters parameters, SearchQuery query, CancellationToken ct)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        using var writeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        writeTimeout.CancelAfter(options.HistoryRecordTimeoutMs);
        try
        {
            await history.RememberAsync(new SearchToRemember(userId, SingleSpaced(query.Q), query.Lang,
                query.LocalityId, FiltersOf(parameters)), writeTimeout.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Could not keep a search in the user's history");
        }
    }

    /// <summary>"plumber  in HSR" and "plumber in HSR" are one entry, as they are one search (ENG-02).</summary>
    internal static string SingleSpaced(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The filters, radius and sort the request set, by their API-20.1 names.</summary>
    internal static Dictionary<string, string> FiltersOf(SearchParameters parameters)
    {
        var invariant = CultureInfo.InvariantCulture;
        (string Name, string? Value)[] sent =
        [
            ("radiusKm", parameters.RadiusKm?.ToString(invariant)),
            ("autoExpand", parameters.AutoExpand?.ToString().ToLowerInvariant()),
            ("categoryId", parameters.CategoryId?.ToString()),
            ("resultKinds", JoinedOrNull(parameters.ResultKinds)),
            ("priceType", JoinedOrNull(parameters.PriceType)),
            ("minPrice", parameters.MinPrice?.ToString(invariant)),
            ("maxPrice", parameters.MaxPrice?.ToString(invariant)),
            ("minRating", parameters.MinRating?.ToString(invariant)),
            ("openNow", parameters.OpenNow?.ToString().ToLowerInvariant()),
            ("liveStatus", parameters.LiveStatus),
            ("inStockOnly", parameters.InStockOnly?.ToString().ToLowerInvariant()),
            ("verifiedOnly", parameters.VerifiedOnly?.ToString().ToLowerInvariant()),
            ("sort", parameters.Sort)
        ];
        return sent.Where(filter => filter.Value is not null)
            .ToDictionary(filter => filter.Name, filter => filter.Value!, StringComparer.Ordinal);
    }

    private static string? JoinedOrNull(string[]? values) =>
        values is { Length: > 0 } ? string.Join(',', values) : null;
}
