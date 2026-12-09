using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// DEC-020 part 4 (owner idea 5): an answered first page of a typed search that found nothing adds one to
/// <c>search.zero_result_searches</c> for its day (IST), normalised query, locality and the names of the filters that
/// narrowed it (<see cref="FiltersOf"/>; DEC-020 item 7), so admins can see what people look for and don't find, such
/// as verified plumbers or something cheaper in a locality. Anonymous by design: no user, session, device,
/// coordinates, raw text or filter values, and runs of 7 or more digits (phone numbers) are masked. A search holding
/// an email address is not counted. Counting is best effort and bounded by <see cref="SearchOptions.RecordTimeoutMs"/>:
/// the search has been answered, so a failure is logged and the answer stands. Two replicas counting the same row
/// meet on its unique key and both counts are kept.
/// </summary>
internal sealed partial class ZeroResultLog(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, QueryVocabularyCache vocabularies,
    SearchOptions options, ILogger<ZeroResultLog> logger)
{
    /// <summary>India Standard Time has no daylight saving, so a fixed offset gives the calendar day.</summary>
    internal static readonly TimeSpan IndiaStandardTime = TimeSpan.FromMinutes(330);

    /// <summary>The longest query the table keeps (0023's CHECK).</summary>
    internal const int MaxStoredQueryLength = 200;

    private const string MaskedNumber = "#";

    /// <summary>
    /// Every way a search can be narrowed, named as 0024's CHECK lists them, in the order they are stored, so one set
    /// of filters always makes the same row. A sort narrows nothing. Every <see cref="SearchFilters"/> property must be
    /// here; a unit test fails when one isn't.
    /// </summary>
    private static readonly (string Name, Func<SearchQuery, bool> IsUsedBy)[] NarrowingFilters =
    [
        ("RADIUS", query => query.RadiusKm is not null),
        // The ladder turned off keeps the search at its first ring, like a manual radius.
        ("NO_AUTO_EXPAND", query => !query.AutoExpand),
        ("CATEGORY", query => query.Filters.CategoryId is not null),
        ("RESULT_KINDS", query => query.Filters.ResultKinds.Count > 0),
        ("PRICE_TYPES", query => query.Filters.PriceTypes.Count > 0),
        ("MIN_PRICE", query => query.Filters.MinPrice is not null),
        ("MAX_PRICE", query => query.Filters.MaxPrice is not null),
        ("MIN_RATING", query => query.Filters.MinRating is not null),
        ("IN_STOCK", query => query.Filters.InStockOnly),
        ("VERIFIED", query => query.Filters.VerifiedOnly)
    ];

    /// <summary>Every name <see cref="FiltersOf"/> can write, in order; the table's CHECK must allow each.</summary>
    internal static IReadOnlyList<string> FilterNames { get; } =
        Array.AsReadOnly(NarrowingFilters.Select(filter => filter.Name).ToArray());

    public async Task RecordAsync(SearchParameters parameters, SearchQuery query, SearchResult result,
        CancellationToken ct)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        if (result.Results.Count > 0) return;
        // An email address names someone, and normalising has already taken its "@" apart, so a search holding one
        // is not counted at all (05 §4 data minimisation; ST-033 security review).
        if (EmailAddress().IsMatch(query.Q)) return;
        var normalizedQuery = CutToStoredLength(Masked(result.Query.Normalized));
        if (normalizedQuery.Length == 0) return;
        using var writeTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        writeTimeout.CancelAfter(options.RecordTimeoutMs);
        try
        {
            var vocabulary = await vocabularies.GetAsync(writeTimeout.Token);
            await CountAsync(normalizedQuery, LocalityOf(query, result, vocabulary), FiltersOf(query),
                writeTimeout.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // perf/run.sh counts "Could not count a search" to fail a perf run that skipped counting.
            logger.LogWarning(exception, "Could not count a search that found nothing");
        }
    }

    /// <summary>
    /// The names of the filters, manual radius or turned-off radius ladder that narrowed the search, without their
    /// values: empty for a search without them. Its query may well find something without them, so the report keeps
    /// such a search apart and says what narrowed it ("verified only", "max price"): the gap is then in that kind of
    /// provider, not in the query (DEC-020 item 7).
    /// </summary>
    internal static string[] FiltersOf(SearchQuery query) =>
        NarrowingFilters.Where(filter => filter.IsUsedBy(query)).Select(filter => filter.Name).ToArray();

    /// <summary>
    /// The day the search was made on in India, for the report's date range (ANA: business-local days).
    /// </summary>
    internal static DateOnly IndianDayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(instant.ToOffset(IndiaStandardTime).DateTime);

    /// <summary>Phone numbers and other long numbers become "#", so the log can't hold someone's number.</summary>
    internal static string Masked(string normalizedQuery) =>
        LongNumber().Replace(normalizedQuery, MaskedNumber).Trim();

    /// <summary>
    /// At most <see cref="MaxStoredQueryLength"/> UTF-16 units, cut between whole characters. Normalising can lengthen
    /// a query past the API's limit (a ligature unfolds to two letters), and half a Kannada letter isn't text.
    /// </summary>
    internal static string CutToStoredLength(string text)
    {
        if (text.Length <= MaxStoredQueryLength) return text;
        // Where each whole character starts: the cut falls at the last start within the limit, as every character
        // before it ends there or earlier. The first starts at 0, so there always is one.
        var characterStarts = StringInfo.ParseCombiningCharacters(text);
        return text[..characterStarts.Last(start => start <= MaxStoredQueryLength)].TrimEnd();
    }

    /// <summary>
    /// The place searched: the one named in the query, else the locality the client chose, else the locality whose
    /// centre is nearest the origin within <see cref="SearchZeroResultOptions.MaxLocalityDistanceKm"/>.
    /// </summary>
    internal Guid? LocalityOf(SearchQuery query, SearchResult result, QueryVocabulary vocabulary)
    {
        if (result.Query.InterpretedLocation is { } place) return place.LocalityId;
        if (query.LocalityId is { } chosen) return chosen;
        var origin = result.Location.Origin;
        var nearest = vocabulary.Source.Localities
            .Select(locality => (locality.Id, DistanceKm: ApproximateDistanceKm(origin, locality)))
            .Where(candidate => candidate.DistanceKm <= options.ZeroResults.MaxLocalityDistanceKm)
            .OrderBy(candidate => candidate.DistanceKm).ThenBy(candidate => candidate.Id)
            .Select(candidate => (Guid?)candidate.Id).FirstOrDefault();
        return nearest;
    }

    /// <summary>
    /// Straight-line distance on a flat projection around the two points: within a few hundred metres over the
    /// kilometres compared here, which is all a "nearest locality" needs.
    /// </summary>
    internal static double ApproximateDistanceKm(SearchPoint origin, VocabularyLocality locality)
    {
        const double kmPerDegreeLatitude = 110.574;
        const double kmPerDegreeLongitudeAtEquator = 111.320;
        var meanLatitudeRadians = (origin.Lat + locality.Lat) / 2 * Math.PI / 180;
        var northKm = (locality.Lat - origin.Lat) * kmPerDegreeLatitude;
        var eastKm = (locality.Lon - origin.Lon) * kmPerDegreeLongitudeAtEquator * Math.Cos(meanLatitudeRadians);
        return Math.Sqrt(northKm * northKm + eastKm * eastKm);
    }

    private async Task CountAsync(string normalizedQuery, Guid? localityId, string[] filters, CancellationToken ct)
    {
        var searchedAt = clock.UtcNow;
        var parameters = new DynamicParameters(
            new { id = ids.NewId(), normalizedQuery, localityId, filters, searchedAt });
        // Dapper has no mapping for DateOnly; Npgsql writes it as a date once the type is given.
        parameters.Add("day", IndianDayOf(searchedAt), DbType.Date);
        await using var connection = await database.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.zero_result_searches
              (id, day, normalized_query, locality_id, filters, search_count, last_searched_at)
            VALUES (@id, @day, @normalizedQuery, @localityId, @filters, 1, @searchedAt)
            ON CONFLICT (day, normalized_query, locality_id, filters) DO UPDATE
              SET search_count = zero_result_searches.search_count + 1,
                  last_searched_at = greatest(zero_result_searches.last_searched_at, EXCLUDED.last_searched_at)
            """, parameters, cancellationToken: ct));
    }

    /// <summary>7 or more digits, single spaces or <c>- . /</c> allowed between them ("98450 12345").</summary>
    [GeneratedRegex(@"\d(?:[ \-./]?\d){6,}", RegexOptions.CultureInvariant)]
    private static partial Regex LongNumber();

    /// <summary>An email address: text, "@", then a domain with a dot.</summary>
    [GeneratedRegex(@"[^\s@]+@[^\s@]+\.[^\s@]+", RegexOptions.CultureInvariant)]
    private static partial Regex EmailAddress();
}
