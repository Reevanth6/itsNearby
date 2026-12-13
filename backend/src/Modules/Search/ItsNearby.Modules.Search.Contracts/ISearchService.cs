using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace ItsNearby.Modules.Search.Contracts;

/// <summary>
/// Search engine abstraction (ADR-05). The Postgres search ships in R0 (ST-032); an OpenSearch provider comes later,
/// chosen by the "search.engine" flag (postgres | shadow | opensearch). Both answer with the same result.
/// Ranking MUST NOT take plan, payment or entitlement inputs (D010, SRCH-04.1): <see cref="SearchQuery"/> has none.
/// </summary>
public interface ISearchService
{
    /// <summary>
    /// One page of results, or the 03 §4.2 error that stops it (<c>invalid_cursor</c>, <c>sign_in_required</c>,
    /// <c>validation_failed</c>, and <c>dependency_unavailable</c> while the search engine is too busy).
    /// </summary>
    Task<SearchOutcome> SearchAsync(SearchQuery query, CancellationToken ct);
}

/// <summary>
/// A page of results or the error that refused the search; built only by <see cref="Of"/> or
/// <see cref="Refused"/>, so exactly one of the two is set.
/// </summary>
public sealed record SearchOutcome
{
    private SearchOutcome(SearchResult? result, SearchError? error) { Result = result; Error = error; }

    /// <summary>The answered page; null when the search was refused.</summary>
    public SearchResult? Result { get; }

    /// <summary>Why the search was refused; null when a page was answered.</summary>
    public SearchError? Error { get; }

    /// <summary>A page was answered: <see cref="Result"/> is set; otherwise <see cref="Error"/> says why not.</summary>
    [MemberNotNullWhen(true, nameof(Result))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsAnswered => Error is null;

    /// <summary>
    /// An answered page. Checked at run time, not only by nullable analysis, because every search provider
    /// (Postgres now, OpenSearch under ADR-05) builds outcomes through it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is null.</exception>
    public static SearchOutcome Of(SearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new(result, null);
    }

    /// <summary>
    /// A refused search, with the 03 §4.2 error that says why; checked at run time like <see cref="Of"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is null.</exception>
    public static SearchOutcome Refused(SearchError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(null, error);
    }
}

/// <summary>
/// A refused search: a 03 §4.2 code, its message and HTTP status, and when the caller may try again, if waiting helps.
/// </summary>
public sealed record SearchError(string Code, string Message, int Status, int? RetryAfterSeconds = null);

/// <summary>What a result is (01 §3.3, D002): its tier, best first.</summary>
public enum ResultKind
{
    /// <summary>A provider-published offer matching the query (EXACT_OFFER).</summary>
    ExactOffer,

    /// <summary>A first-party branch matching a service or category, or the provider's name (PROVIDER).</summary>
    Provider,

    /// <summary>A branch that may carry the product; availability not confirmed (POTENTIAL_SELLER).</summary>
    PotentialSeller
}

/// <summary>
/// Result order (API-20.1, 01 §3.5). The tier always comes first (D002); sorts never use entitlement.
/// </summary>
public enum SearchSort
{
    /// <summary>Tier, then score (07 §4.5).</summary>
    Relevance,

    /// <summary>Tier, then distance; a service-area provider covering the origin counts as 0 km.</summary>
    Distance,

    /// <summary>Tier, then price low to high among FIXED and STARTING_AT; other prices and none last.</summary>
    PriceLow
}

/// <summary>Where the origin came from (03 §4.7 <c>originSource</c>).</summary>
public enum OriginSource
{
    /// <summary>A place named in the query (SRCH-03.1).</summary>
    QueryText,

    /// <summary>A point the client sent (a GPS fix, or a point the client chose).</summary>
    Device,

    /// <summary>A gazetteer locality the client sent (<c>localityId</c>).</summary>
    Manual
}

/// <summary>
/// The filters of API-20.1 that search documents can answer (01 §3.5, DEC-019). Open now and live status come with
/// the branch details (ST-040).
/// </summary>
public sealed record SearchFilters
{
    /// <summary>The category and every category below it.</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>Empty means every kind.</summary>
    public IReadOnlyList<ResultKind> ResultKinds { get; init; } = [];

    /// <summary>FIXED, STARTING_AT, HOURLY, QUOTE; empty means any (or none).</summary>
    public IReadOnlyList<string> PriceTypes { get; init; } = [];

    /// <summary>INR. With <see cref="MaxPrice"/>, only FIXED and STARTING_AT prices qualify (01 §3.5).</summary>
    public decimal? MinPrice { get; init; }

    public decimal? MaxPrice { get; init; }

    /// <summary>The platform rating only; third-party ratings never count (01 §3.5).</summary>
    public double? MinRating { get; init; }

    /// <summary>Offers in stock (IN_STOCK, LOW_STOCK) and confirmed within their category's window.</summary>
    public bool InStockOnly { get; init; }

    public bool VerifiedOnly { get; init; }

    /// <summary>01 §3.5: open now by the branch's hours, holidays and special hours (01 §4.6).</summary>
    public bool OpenNow { get; init; }

    /// <summary>01 §3.5 "Available now (recently confirmed)": a live status of AVAILABLE that hasn't expired.</summary>
    public bool LiveStatusAvailable { get; init; }
}

/// <summary>
/// DEC-026 item 4: what the visitor chose about a place the words name. <see cref="Off"/> keeps an applied place from
/// being the origin ("Use my location instead", SRCH-03.1); <see cref="Offered"/> takes the place "Did you mean"
/// offered for the same words (SRCH-03.2).
/// </summary>
public sealed record QueryPlaceChoice
{
    public static readonly QueryPlaceChoice Off = new();

    public static QueryPlaceChoice Offered(Guid localityId) => new() { OfferedLocalityId = localityId };

    /// <summary>The offered place's locality; null for <see cref="Off"/>.</summary>
    public Guid? OfferedLocalityId { get; init; }

    [JsonIgnore]
    public bool IsOff => OfferedLocalityId is null;
}

/// <summary>
/// A search request (API-20.1) after HTTP validation. The origin is <see cref="Lat"/>/<see cref="Lon"/> or a
/// <see cref="LocalityId"/>; a place in <see cref="Q"/> replaces it (SRCH-03.1). <see cref="IsSignedIn"/> only sets the
/// depth cap (SRCH-X4); nothing about the caller reaches ranking.
/// </summary>
public sealed record SearchQuery
{
    public string Q { get; init; } = "";

    public double? Lat { get; init; }

    public double? Lon { get; init; }

    public Guid? LocalityId { get; init; }

    /// <summary>
    /// DEC-026 item 4; null when the visitor chose nothing, and always without typed text. Left out of the request's
    /// fingerprint when null, so a cursor written before the parameter existed still pages its search.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QueryPlaceChoice? QueryPlace { get; init; }

    /// <summary>A manual radius: searched exactly, never expanded (LOC-03, 01 §3.4).</summary>
    public int? RadiusKm { get; init; }

    public bool AutoExpand { get; init; } = true;

    /// <summary>en or kn: the language of names in the response, not of the query (SRCH-02).</summary>
    public string Lang { get; init; } = "en";

    public SearchFilters Filters { get; init; } = new();

    public SearchSort Sort { get; init; } = SearchSort.Relevance;

    /// <summary>The previous page's <c>nextCursor</c>; null for the first page.</summary>
    public string? Cursor { get; init; }

    /// <summary>API-01.4: 20 by default, at most 50.</summary>
    public int Limit { get; init; } = 20;

    public bool IsSignedIn { get; init; }
}

/// <summary>
/// The response of API-20.1 (03 §4.7 SearchResponse) without <c>searchStateId</c>, which the API adds.
/// </summary>
public sealed record SearchResult(
    QuerySummary Query,
    SearchLocation Location,
    IReadOnlyList<ResultCard> Results,
    string? NextCursor,
    SearchMeta Meta,
    IReadOnlyList<string> Notices);

/// <summary>
/// How the query was understood (SRCH-03.3: each component with its confidence, rounded to 2 places). Intent is
/// PRODUCT, SERVICE, MIXED or CATEGORY_BROWSE.
/// </summary>
public sealed record QuerySummary(
    string Raw,
    string Normalized,
    string? DetectedLocale,
    string Intent,
    double IntentConfidence,
    InterpretedPlace? InterpretedLocation,
    InterpretedCategoryName? InterpretedCategory,
    InterpretedBrandName? InterpretedBrand,
    DidYouMean? DidYouMean,
    bool Uncertain);

/// <summary>A place from the query applied as the origin (SRCH-03.1). Source is QUERY_TEXT.</summary>
public sealed record InterpretedPlace(Guid LocalityId, string Name, string Source, double Confidence);

public sealed record InterpretedCategoryName(Guid Id, string Name, double Confidence);

public sealed record InterpretedBrandName(string Name, double Confidence);

/// <summary>
/// SRCH-03.2: a place or category below the threshold, offered and never applied. Kind is LOCATION or CATEGORY; the id
/// lets the client apply it (a localityId or a categoryId).
/// </summary>
public sealed record DidYouMean(string Kind, Guid Id, string Name, double Confidence);

/// <summary>
/// Where results were looked for (LOC-03.1): the origin to 3 decimal places, its source, the radius used and, when the
/// ladder widened, the radius it started from. Mode is AUTO or MANUAL.
/// </summary>
public sealed record SearchLocation(
    SearchPoint Origin,
    string OriginSource,
    int RadiusKm,
    int? RadiusExpandedFromKm,
    bool AutoExpanded,
    string RadiusMode);

public sealed record SearchPoint(double Lat, double Lon);

/// <summary>Third-party status: OK, UNAVAILABLE or DISABLED (flag <c>third_party_places</c>, OD-04).</summary>
public sealed record SearchMeta(string ThirdPartyStatus, IReadOnlyList<SearchAttribution> Attributions);

public sealed record SearchAttribution(string Source, string Text, string? LogoUrl);

/// <summary>
/// One result (03 §4.7 ResultCard), discriminated by <see cref="ResultKind"/>. Fields a kind doesn't carry are left
/// out of the JSON: POTENTIAL_SELLER cards never have a price, stock or model (SRCH-05.1), and service-area-only
/// providers never have a distance (LOC-05.1, they have <see cref="CoversYourArea"/>). Display details from the branch
/// (its name on an offer card, locality, hours, live status, phone, photo) come with ST-040 and ST-051 (DEC-019).
/// </summary>
public sealed record ResultCard
{
    /// <summary>EXACT_OFFER, PROVIDER or POTENTIAL_SELLER.</summary>
    public required string ResultKind { get; init; }

    /// <summary>FIRST_PARTY (THIRD_PARTY comes with the third-party adapter, OD-04).</summary>
    public required string Source { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? OfferId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CatalogItemId { get; init; }

    /// <summary>The offer's title on an offer card; the branch's name on a branch card is <see cref="Name"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Brand { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Model { get; init; }

    public required Guid BranchId { get; init; }

    public required Guid BusinessId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    /// <summary>STOREFRONT, SERVICE_AREA_ONLY or HYBRID.</summary>
    public required string LocationType { get; init; }

    /// <summary>
    /// Straight-line, to 2 decimal places so clients can show "850 m" or "1.2 km" (UX-DS-16); storefront and hybrid
    /// only (07 SQ-2, LOC-05.1).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? DistanceKm { get; init; }

    /// <summary>True when a service area covers the origin and no distance is shown ("Serves your area").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CoversYourArea { get; init; }

    public required IReadOnlyList<CardCategory> Categories { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardPrice? Price { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardStock? Stock { get; init; }

    /// <summary>True only when stock is fresh and IN_STOCK or LOW_STOCK; always false for a potential seller.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AvailabilityConfirmed { get; init; }

    /// <summary>A potential seller's "Product availability not confirmed", in the request's language.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Disclaimer { get; init; }

    public required bool IsVerifiedProvider { get; init; }

    /// <summary>MANAGED, UNMANAGED or NEVER_MANAGED: clients show a stale-data notice for the last two.</summary>
    public required string ManagementStatus { get; init; }

    /// <summary>The branch's locality, in the request's language (ST-040 slice 2, from the profile).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LocalityName { get; init; }

    /// <summary>ACTIVE, TEMPORARILY_CLOSED or PERMANENTLY_CLOSED (01 §4.6: "Temporarily closed" on the card).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OperationalStatus { get; init; }

    /// <summary>
    /// Open now by the branch's hours, holidays and special hours (01 §4.6); absent on a potential seller's card and
    /// when hours are not provided.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OpenNow { get; init; }

    /// <summary>Today's hours in Asia/Kolkata, in order; empty on a day it doesn't open.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ResultCardHours>? TodayHours { get; init; }

    /// <summary>The provider's live status (01 §4.7), never for a closed or unmanaged business.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ResultCardLiveStatus? LiveStatus { get; init; }

    /// <summary>The platform rating; never merged with a third-party rating (REV-03).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardRating? Rating { get; init; }

    /// <summary>Always false in V1: sponsored cards are a separate list behind a flag that is off (03 §4.7).</summary>
    public bool IsSponsored { get; init; }
}

public sealed record CardCategory(Guid Id, string Name);

/// <summary>"HH:mm"; a whole day closes at "24:00" (01 §4.6).</summary>
public sealed record ResultCardHours(string OpensAt, string ClosesAt);

/// <summary>AVAILABLE, BUSY or UNAVAILABLE, current until it expires (01 §4.7, PROV-06.1).</summary>
public sealed record ResultCardLiveStatus(
    string Status, DateTimeOffset SetAt, DateTimeOffset ExpiresAt, bool IsCurrent);

/// <summary>
/// A price (01 §5.2): FIXED, STARTING_AT ("from"), HOURLY or QUOTE (no amount, "Price on request"), in INR, with when
/// it was last confirmed and its freshness: FRESH, AGING or STALE (01 §5.4).
/// </summary>
public sealed record CardPrice(
    string Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    string Freshness);

/// <summary>Stock of a product offer and its freshness: a STALE stock is never shown as "In stock" (01 §3.3).</summary>
public sealed record CardStock(string Status, DateTimeOffset? ConfirmedAt, string Freshness);

public sealed record CardRating(CardPlatformRating Platform);

public sealed record CardPlatformRating(double Avg, int Count);
