using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Where a page ended, in the order results are sorted (07 SR-5): the place, the sort's own value (0 for relevance,
/// the distance, or the price), the score, the distance, the branch and the document. The next page starts after it.
/// </summary>
internal sealed record ResultPosition(
    ResultPlace Place, double SortValue, double Score, double DistanceKm, Guid BranchId, Guid Id)
    : IComparable<ResultPosition>
{
    /// <summary>Place and sort value ascending, score descending, then distance, branch, document ascending.</summary>
    public int CompareTo(ResultPosition? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var byPlace = Place.CompareTo(other.Place);
        if (byPlace != 0) return byPlace;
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
    string RequestHash, int RadiusKm, DateTimeOffset RankedAt, ResultPosition After, int ReturnedCount)
{
    /// <summary>Set when it is sealed (<see cref="SearchTokens.WriteCursor"/>).</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// The words of a second look (DEC-110), when the pages are of those: later pages search them and nothing else, so
    /// what is indexed in between can't change what the list is of.
    /// </summary>
    public string? SecondLookText { get; init; }
}

/// <summary>A <c>searchStateId</c> (SRCH-06.1): the request and the cursor of the page it answered.</summary>
internal sealed record SearchState(SearchQuery Query, DateTimeOffset ExpiresAt);

/// <summary>
/// Seals and opens cursors and search states: JSON, encrypted (AES-256-GCM) with a key made from
/// <see cref="SearchOptions.StateSigningKey"/>. Each kind of token is bound to its own purpose, so a state can't be
/// used as a cursor. Every token expires <see cref="SearchPaging.StateLifetimeMinutes"/> after it is issued. A token
/// that was altered, expired or isn't one reads as null: the caller answers <c>400 invalid_cursor</c> (03 §4.2).
/// Sealed, not only signed: a cursor holds a result's exact score, and the score tells whether a shop is under a
/// serious report, which nobody outside is told (DEC-104 item 2).
/// </summary>
internal sealed class SearchTokens(SearchOptions options, IClock clock)
{
    // The number goes up when an older token must be refused. Cursor v2 (ST-060 design §23.14 item 7): it holds its
    // page's last score, and the scores changed (Match:Identity, Title 0.95), so an older one would repeat or skip
    // results. Cursor v3 and state v2 (ST-119): sealed, no longer only signed. Cursor v4 (DEC-110) and v5 (DEC-117):
    // the order of the places changed (ResultPlace).
    private const string CursorPurpose = "itsnearby.search.cursor.v5";
    private const string StatePurpose = "itsnearby.search.state.v2";
    private const string KeyPurpose = "itsnearby.search.tokens";
    private const short KeyVersion = 1;
    private const int KeyBytes = 32;

    private static readonly JsonSerializerOptions TokenJson = new(JsonSerializerDefaults.Web);

    private readonly FieldEncryptor sealer = new(new FieldEncryptionOptions
    {
        CurrentKeyVersion = KeyVersion,
        Keys = new Dictionary<short, byte[]>
        {
            [KeyVersion] = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.StateSigningKey),
                KeyBytes, info: Encoding.UTF8.GetBytes(KeyPurpose))
        }
    });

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

    public string WriteCursor(SearchCursor cursor) =>
        Seal(CursorPurpose, cursor with { ExpiresAt = clock.UtcNow + Lifetime });

    public SearchCursor? ReadCursor(string token) =>
        Open<SearchCursor>(CursorPurpose, token) is { } cursor && cursor.ExpiresAt > clock.UtcNow ? cursor : null;

    /// <summary>The state of one page: its request, with the cursor that led to it.</summary>
    public string WriteState(SearchQuery query) =>
        Seal(StatePurpose, new SearchState(query with { IsSignedIn = false }, clock.UtcNow + Lifetime));

    public SearchQuery? ReadState(string token) =>
        Open<SearchState>(StatePurpose, token) is { } state && state.ExpiresAt > clock.UtcNow ? state.Query : null;

    private string Seal<T>(string purpose, T payload) =>
        Base64Url.EncodeToString(sealer.Encrypt(JsonSerializer.Serialize(payload, TokenJson), purpose).Ciphertext);

    private T? Open<T>(string purpose, string token) where T : class
    {
        try
        {
            var sealedToken = new EncryptedValue(Base64Url.DecodeFromChars(token), KeyVersion);
            return JsonSerializer.Deserialize<T>(sealer.Decrypt(sealedToken, purpose), TokenJson);
        }
        catch (Exception notOurs) when (notOurs is FormatException or CryptographicException)
        {
            // Not base64url, or not sealed here for this purpose: answered as invalid, whatever is wrong with it.
            return null;
        }
    }
}
