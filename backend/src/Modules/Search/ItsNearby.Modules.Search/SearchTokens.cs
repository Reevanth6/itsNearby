using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Where a page ended, in the order results are sorted (07 SR-5): the tier, the sort's own value (0 for relevance,
/// the distance, or the price), the score, the distance, the branch and the document. The next page starts after it.
/// </summary>
internal sealed record ResultPosition(
    int Tier, double SortValue, double Score, double DistanceKm, Guid BranchId, Guid Id)
    : IComparable<ResultPosition>
{
    /// <summary>Tier and sort value ascending, score descending, then distance, branch, document ascending.</summary>
    public int CompareTo(ResultPosition? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var byTier = Tier.CompareTo(other.Tier);
        if (byTier != 0) return byTier;
        var bySortValue = SortValue.CompareTo(other.SortValue);
        if (bySortValue != 0) return bySortValue;
        var byScore = other.Score.CompareTo(Score);
        if (byScore != 0) return byScore;
        var byDistance = DistanceKm.CompareTo(other.DistanceKm);
        if (byDistance != 0) return byDistance;
        var byBranch = BranchId.CompareTo(other.BranchId);
        return byBranch != 0 ? byBranch : Id.CompareTo(other.Id);
    }
}

/// <summary>
/// A <c>nextCursor</c> (API-01.4, 07 SR-5): which search it continues (a hash of the request), the radius the first
/// page settled on (so later pages don't probe again), when the first page was ranked (so freshness is scored at the
/// same moment and the order stays stable), where the last page ended and how many results were already returned
/// (the depth caps, SRCH-X4).
/// </summary>
internal sealed record SearchCursor(
    string RequestHash, int RadiusKm, DateTimeOffset RankedAt, ResultPosition After, int ReturnedCount,
    DateTimeOffset ExpiresAt);

/// <summary>A <c>searchStateId</c> (SRCH-06.1): the request and the cursor of the page it answered.</summary>
internal sealed record SearchState(SearchQuery Query, DateTimeOffset ExpiresAt);

/// <summary>
/// Signs and reads cursors and search states: base64url(JSON) "." base64url(HMAC-SHA256). The key is
/// <see cref="SearchOptions.StateSigningKey"/>; each kind of token is signed with its own purpose, so a state can't be
/// used as a cursor. Every token expires <see cref="SearchPaging.StateLifetimeMinutes"/> after it is issued. A token
/// that was altered, expired or isn't one reads as null: the caller answers <c>400 invalid_cursor</c> (03 §4.2).
/// Signing only: a token is readable, and holds nothing the client didn't send (its query and origin) besides
/// positions and counts.
/// </summary>
internal sealed class SearchTokens(SearchOptions options, IClock clock)
{
    // v2 (ST-060 design §23.14 item 7): a cursor holds its page's last score, and the scores changed (Match:Identity,
    // Title 0.95), so an older cursor is refused rather than repeating or skipping results.
    private const string CursorPurpose = "itsnearby.search.cursor.v2";
    private const string StatePurpose = "itsnearby.search.state.v1";
    private const char Separator = '.';

    private static readonly JsonSerializerOptions TokenJson = new(JsonSerializerDefaults.Web);

    private readonly byte[] key = Encoding.UTF8.GetBytes(options.StateSigningKey);

    private TimeSpan Lifetime => TimeSpan.FromMinutes(options.Paging.StateLifetimeMinutes);

    /// <summary>
    /// The request's fingerprint: everything that decides which results exist and their order. Page size, language
    /// and the caller are left out, so they may change between pages.
    /// </summary>
    public static string RequestHashOf(SearchQuery query)
    {
        var searched = query with { Cursor = null, Limit = 0, Lang = "", IsSignedIn = false };
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(searched, TokenJson));
        return Base64Url.EncodeToString(hash.AsSpan(0, 16));
    }

    public string WriteCursor(string requestHash, int radiusKm, DateTimeOffset rankedAt, ResultPosition after,
        int returnedCount) =>
        Sign(CursorPurpose, new SearchCursor(requestHash, radiusKm, rankedAt, after, returnedCount,
            clock.UtcNow + Lifetime));

    public SearchCursor? ReadCursor(string token) =>
        Read<SearchCursor>(CursorPurpose, token) is { } cursor && cursor.ExpiresAt > clock.UtcNow ? cursor : null;

    /// <summary>The state of one page: its request, with the cursor that led to it.</summary>
    public string WriteState(SearchQuery query) =>
        Sign(StatePurpose, new SearchState(query with { IsSignedIn = false }, clock.UtcNow + Lifetime));

    public SearchQuery? ReadState(string token) =>
        Read<SearchState>(StatePurpose, token) is { } state && state.ExpiresAt > clock.UtcNow ? state.Query : null;

    private string Sign<T>(string purpose, T payload)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(payload, TokenJson);
        return $"{Base64Url.EncodeToString(body)}{Separator}{Base64Url.EncodeToString(MacOf(purpose, body))}";
    }

    private T? Read<T>(string purpose, string token) where T : class
    {
        var parts = token.Split(Separator);
        if (parts.Length != 2) return null;
        try
        {
            var body = Base64Url.DecodeFromChars(parts[0]);
            var mac = Base64Url.DecodeFromChars(parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(mac, MacOf(purpose, body))) return null;
            return JsonSerializer.Deserialize<T>(body, TokenJson);
        }
        catch (FormatException)
        {
            // Not base64url: a token the client mangled, answered as invalid like any other bad token.
            return null;
        }
    }

    /// <summary>The purpose is signed with the body: a cursor is never accepted as a search state.</summary>
    private byte[] MacOf(string purpose, byte[] body)
    {
        byte[] signed = [.. Encoding.UTF8.GetBytes(purpose), (byte)Separator, .. body];
        return HMACSHA256.HashData(key, signed);
    }
}
