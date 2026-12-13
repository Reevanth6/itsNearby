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
/// session and the required consents, DEC-006, LEG-02) before anything is kept: the endpoint's caller check
/// (<see cref="ContactViewers"/>, ST-041), which ran beside the search, says so. The write is best effort
/// (<see cref="BestEffortWriter"/>).
/// </summary>
internal sealed class SearchHistoryRecorder(
    ISearchHistory history, BestEffortWriter writer, ILogger<SearchHistoryRecorder> logger)
{
    /// <summary>perf/lib/log-readers.sh counts "Could not keep a search": too many fail a perf run.</summary>
    private const string NotKept = "Could not keep a search in the user's history";

    /// <param name="userId">
    /// The caller when they passed the default policy, else null (a guest, or a failed check).
    /// </param>
    /// <param name="parameters">The request as sent.</param>
    /// <param name="query">The search it was read as.</param>
    /// <param name="ct">The request's cancellation.</param>
    public async Task RecordAsync(Guid? userId, SearchParameters parameters, SearchQuery query, CancellationToken ct)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        if (userId is not { } user) return;
        await writer.WriteAsync(NotKept, logger, (connection, limit) => history.RememberAsync(
            new SearchToRemember(user, SingleSpaced(query.Q), query.Lang, query.LocalityId, FiltersOf(parameters)),
            connection, limit), ct);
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
            ("queryPlace", parameters.QueryPlace),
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
