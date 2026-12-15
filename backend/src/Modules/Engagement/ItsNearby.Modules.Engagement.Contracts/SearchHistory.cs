using System.Data.Common;

namespace ItsNearby.Modules.Engagement.Contracts;

/// <summary>
/// A signed-in user's recent search (ENG-02, 03 §3.7 <c>engagement.search_history</c>): the query as typed, the
/// language of the request, the locality searched near when known, and the filters as API-20.1 parameter names and
/// values, so a client can run it again. Never coordinates (03 §3.7).
/// </summary>
public sealed record RecentSearch(
    Guid Id,
    string QueryText,
    string? Locale,
    Guid? LocalityId,
    IReadOnlyDictionary<string, string> Filters,
    DateTimeOffset SearchedAt);

/// <summary>A search a signed-in user ran, to keep in their history.</summary>
public sealed record SearchToRemember(
    Guid UserId,
    string QueryText,
    string? Locale,
    Guid? LocalityId,
    IReadOnlyDictionary<string, string> Filters);

/// <summary>
/// The search history Engagement keeps for signed-in users (ENG-02, API-30.7, DEC-020), for Search: the recent
/// searches it suggests (SRCH-01.2 RECENT) and the searches it records. Guests keep theirs on the device.
/// </summary>
public interface ISearchHistory
{
    /// <summary>The user's recent searches, newest first: at most the history's size (50, ENG-02).</summary>
    Task<IReadOnlyList<RecentSearch>> RecentAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Keeps <paramref name="search"/> as the user's newest, unless they turned recording off. The same query
    /// searched again moves to the top rather than repeating; the oldest beyond the history's size are removed.
    /// Written over the caller's open <paramref name="connection"/>, in a transaction of its own.
    /// </summary>
    Task RememberAsync(SearchToRemember search, DbConnection connection, CancellationToken ct);
}
