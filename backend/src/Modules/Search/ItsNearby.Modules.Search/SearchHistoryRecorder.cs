using System.Globalization;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Engagement.Contracts;
using ItsNearby.Modules.Search.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// ENG-02, DEC-020: a signed-in user's answered first-page search with typed text goes to their history in
/// Engagement, with the locality and filters as sent (API-20.1 names), so a client can run it again; never the
/// coordinates (03 §3.7). Later pages, replays and category browses are the same search or no typed search, and are
/// skipped before anything is read. The endpoint is open to guests, so the caller must meet the default policy (a live
/// session and the required consents, DEC-006, LEG-02) before anything is kept. Recording is best effort: the search
/// has been answered, so a failure, or a check and write slower than <see cref="SearchOptions.RecordTimeoutMs"/>, is
/// logged and the answer stands.
/// </summary>
internal sealed class SearchHistoryRecorder(
    ISearchHistory history, SearchOptions options, ILogger<SearchHistoryRecorder> logger)
{
    public async Task RecordAsync(HttpContext context, SearchParameters parameters, SearchQuery query)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        if (SignedInUsers.IdOf(context.User) is null) return;
        var ct = context.RequestAborted;
        using var recordTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        recordTimeout.CancelAfter(options.RecordTimeoutMs);
        try
        {
            if (await SignedInUsers.ConsentedIdOfAsync(context, recordTimeout.Token) is not { } userId) return;
            await history.RememberAsync(new SearchToRemember(userId, SingleSpaced(query.Q), query.Lang,
                query.LocalityId, FiltersOf(parameters)), recordTimeout.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // perf/run.sh counts "Could not keep a search" to fail a perf run that skipped recording.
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
