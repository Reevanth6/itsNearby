using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The query string of <c>GET /v1/search</c> (API-20.1). Lists (<c>resultKinds</c>, <c>priceType</c>) may repeat the
/// parameter or separate values with commas. A value that doesn't bind (<c>lat=north</c>) is a 400 before this runs.
/// </summary>
public sealed class SearchParameters
{
    public string? Q { get; set; }

    /// <summary>DEC-026 item 4: OFF, or the locality id "Did you mean" offered for <see cref="Q"/>.</summary>
    public string? QueryPlace { get; set; }

    public double? Lat { get; set; }
    public double? Lon { get; set; }
    public Guid? LocalityId { get; set; }
    public Guid? SavedLocationId { get; set; }
    public int? RadiusKm { get; set; }
    public bool? AutoExpand { get; set; }
    public string? Lang { get; set; }
    public Guid? CategoryId { get; set; }
    public string[]? ResultKinds { get; set; }
    public string[]? PriceType { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public double? MinRating { get; set; }
    public bool? OpenNow { get; set; }
    public string? LiveStatus { get; set; }
    public bool? InStockOnly { get; set; }
    public bool? VerifiedOnly { get; set; }
    public string? Sort { get; set; }
    public string? Cursor { get; set; }
    public int? Limit { get; set; }

    /// <summary>SRCH-06.1: replays a page's search; every other parameter is then ignored.</summary>
    public string? SearchStateId { get; set; }
}

/// <summary>
/// Reads and checks the parameters (01 §3.2 step 1, 01 §3.5, API-20.1): a 400 <c>validation_failed</c> names the
/// parameter and the rule, never the value sent (it may be personal). Checks that need the taxonomy (a known locality
/// or category) and the origin rule are the search's (<see cref="SearchService"/>).
/// </summary>
internal sealed class SearchRequestReader(SearchOptions options, SearchTokens tokens)
{
    /// <summary>01 §3.5: price filters are whole rupees from 0 to 1 crore.</summary>
    private const decimal MaxPriceInr = 10_000_000;

    /// <summary>
    /// DEC-026 item 4: the <c>queryPlace</c> value that keeps an applied place from being the origin.
    /// </summary>
    public const string QueryPlaceOff = "OFF";

    private const string ProviderKind = "PROVIDER";

    private static readonly Dictionary<string, ResultKind> ResultKindsByName = new()
    {
        ["EXACT_OFFER"] = ResultKind.ExactOffer,
        [ProviderKind] = ResultKind.Provider,
        ["POTENTIAL_SELLER"] = ResultKind.PotentialSeller
    };

    private static readonly Dictionary<string, SearchSort> SortsByName = new()
    {
        ["RELEVANCE"] = SearchSort.Relevance,
        ["DISTANCE"] = SearchSort.Distance,
        ["PRICE_LOW"] = SearchSort.PriceLow
    };

    public Result<SearchQuery> Read(SearchParameters parameters, bool isSignedIn)
    {
        if (parameters.SearchStateId is { } stateId)
            return tokens.ReadState(stateId) is { } state
                ? Result<SearchQuery>.Ok(state with { IsSignedIn = isSignedIn })
                : Result<SearchQuery>.Fail(ToError(SearchErrors.InvalidCursor));

        var query = TextOf(parameters.Q);
        var error = QueryError(query) ?? QueryPlaceError(parameters) ?? OriginError(parameters)
            ?? RadiusError(parameters) ?? FilterError(parameters) ?? PagingError(parameters);
        if (error is not null) return Result<SearchQuery>.Fail(Invalid(error));

        return Result<SearchQuery>.Ok(new SearchQuery
        {
            Q = query,
            // It belongs to the words: a category browse has none, so a stray value changes nothing it keeps.
            QueryPlace = query.Length == 0 ? null : QueryPlaceOf(parameters.QueryPlace),
            Lat = parameters.Lat,
            Lon = parameters.Lon,
            LocalityId = parameters.LocalityId,
            RadiusKm = parameters.RadiusKm,
            AutoExpand = parameters.AutoExpand ?? true,
            Lang = LangOf(parameters.Lang),
            Filters = FiltersOf(parameters),
            Sort = parameters.Sort is { } sort ? SortsByName[sort] : SearchSort.Relevance,
            Cursor = parameters.Cursor,
            Limit = parameters.Limit ?? options.Paging.DefaultLimit,
            IsSignedIn = isSignedIn
        });
    }

    /// <summary>
    /// The home's "Nearby" (API-20.5) as a search: verified businesses around the origin, checked as any other, in one
    /// radius that never widens (DEC-104). Never signed in: its cards show no phone number, so every caller gets the
    /// same answer.
    /// </summary>
    public Result<SearchQuery> ReadNearby(HomeParameters parameters)
    {
        var request = Read(new SearchParameters
        {
            Lat = parameters.Lat,
            Lon = parameters.Lon,
            LocalityId = parameters.LocalityId,
            Lang = parameters.Lang,
            ResultKinds = [ProviderKind],
            VerifiedOnly = true
        }, isSignedIn: false);
        return request.IsSuccess
            ? Result<SearchQuery>.Ok(request.Value with
            {
                IsNearby = true,
                Limit = options.Nearby.MaxItems,
                RadiusKm = options.Nearby.RadiusKm,
                AutoExpand = false
            })
            : request;
    }

    /// <summary>The <c>searchStateId</c> for a page answered for this request (SRCH-06.1).</summary>
    public string StateOf(SearchQuery query) => tokens.WriteState(query);

    public static Error ToError(SearchError error) => new(error.Code, error.Message, error.Status);

    /// <summary>01 §3.2 step 1: control characters stripped, then trimmed.</summary>
    internal static string TextOf(string? raw) =>
        raw is null ? "" : new string(raw.Where(character => !char.IsControl(character)).ToArray()).Trim();

    internal string? QueryError(string query) => query.Length > options.MaxQueryLength
        ? $"q must be at most {options.MaxQueryLength} characters."
        : null;

    /// <summary>Checked with or without typed text, so a malformed value is refused either way.</summary>
    private static string? QueryPlaceError(SearchParameters parameters) =>
        parameters.QueryPlace is null || QueryPlaceOf(parameters.QueryPlace) is not null
            ? null
            : $"queryPlace must be {QueryPlaceOff} or a locality id.";

    /// <summary>OFF, or a locality id; null for no value or a malformed one.</summary>
    internal static QueryPlaceChoice? QueryPlaceOf(string? value)
    {
        if (value == QueryPlaceOff) return QueryPlaceChoice.Off;
        return Guid.TryParse(value, out var localityId) ? QueryPlaceChoice.Offered(localityId) : null;
    }

    private static string? OriginError(SearchParameters parameters)
    {
        if (parameters.SavedLocationId is not null)
            return "savedLocationId is not supported yet: send lat and lon, or localityId.";
        if (parameters.Lat.HasValue != parameters.Lon.HasValue) return "lat and lon must be sent together.";
        if (parameters.Lat.HasValue && parameters.LocalityId.HasValue)
            return "Send either lat and lon or localityId, not both.";
        // Sent together (checked above), so lon is there whenever lat is.
        if (parameters.Lat is { } lat && !IsOnEarth(lat, parameters.Lon.GetValueOrDefault()))
            return "lat must be between -90 and 90 and lon between -180 and 180.";
        return null;
    }

    private string? RadiusError(SearchParameters parameters) =>
        parameters.RadiusKm is { } radiusKm && !options.Expansion.ManualRadii.Contains(radiusKm)
            ? $"radiusKm must be one of {string.Join(", ", options.Expansion.ManualRadii)}."
            : null;

    /// <summary>01 §3.5; API-20.1: <c>liveStatus</c> takes AVAILABLE only.</summary>
    private static string? FilterError(SearchParameters parameters)
    {
        if (parameters.LiveStatus is { } liveStatus && liveStatus != LiveStatuses.Available)
            return "liveStatus must be AVAILABLE.";
        if (ValuesOf(parameters.ResultKinds).Any(kind => !ResultKindsByName.ContainsKey(kind)))
            return "resultKinds must be EXACT_OFFER, PROVIDER or POTENTIAL_SELLER.";
        if (ValuesOf(parameters.PriceType).Any(type => !SearchDocumentValues.PriceTypes.Contains(type)))
            return "priceType must be FIXED, STARTING_AT, HOURLY or QUOTE.";
        if (!IsPrice(parameters.MinPrice) || !IsPrice(parameters.MaxPrice))
            return $"minPrice and maxPrice must be whole rupees from 0 to {MaxPriceInr}.";
        if (parameters.MinPrice > parameters.MaxPrice) return "minPrice must not be more than maxPrice.";
        if (parameters.MinRating is < 0 or > SearchSignals.MaxStars) return "minRating must be from 0 to 5.";
        return parameters.Sort is { } sort && !SortsByName.ContainsKey(sort)
            ? "sort must be RELEVANCE, DISTANCE or PRICE_LOW."
            : null;
    }

    private string? PagingError(SearchParameters parameters) =>
        parameters.Limit is < 1 || parameters.Limit > options.Paging.MaxLimit
            ? $"limit must be from 1 to {options.Paging.MaxLimit}."
            : null;

    /// <summary>Lists in a stable order, so the same filters always make the same cursor fingerprint.</summary>
    private static SearchFilters FiltersOf(SearchParameters parameters) => new()
    {
        CategoryId = parameters.CategoryId,
        ResultKinds = ValuesOf(parameters.ResultKinds).Select(kind => ResultKindsByName[kind]).Order().ToList(),
        PriceTypes = ValuesOf(parameters.PriceType).ToList(),
        MinPrice = parameters.MinPrice,
        MaxPrice = parameters.MaxPrice,
        MinRating = parameters.MinRating,
        InStockOnly = parameters.InStockOnly ?? false,
        VerifiedOnly = parameters.VerifiedOnly ?? false,
        OpenNow = parameters.OpenNow ?? false,
        LiveStatusAvailable = parameters.LiveStatus == LiveStatuses.Available
    };

    private static IEnumerable<string> ValuesOf(string[]? raw) =>
        (raw ?? [])
        .SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    private static bool IsOnEarth(double lat, double lon) => lat is >= -90 and <= 90 && lon is >= -180 and <= 180;

    private static bool IsPrice(decimal? amount) => amount is not { } value || (value >= 0 && value <= MaxPriceInr
        && decimal.Truncate(value) == value);

    /// <summary>The answer's language: kn, or en for anything else (API-20.1).</summary>
    internal static string LangOf(string? lang) =>
        lang == QueryVocabulary.Kannada ? QueryVocabulary.Kannada : QueryVocabulary.English;

    internal static Error Invalid(string message) => new(ErrorCodes.ValidationFailed, message, 400);
}
