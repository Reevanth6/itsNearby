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
/// <c>search.zero_result_searches</c> for its day (IST), normalised query and locality, so admins can see what people
/// look for and don't find. Anonymous by design: no user, session, device, coordinates or raw text, and runs of 7 or
/// more digits (phone numbers) are masked. A search holding an email address is not counted, nor is one narrowed by
/// a filter or radius (<see cref="IsNarrowed"/>), whose empty answer says little about supply. Counting is best
/// effort and bounded by
/// <see cref="SearchOptions.RecordTimeoutMs"/>: the search has been answered, so a failure is logged and the answer
/// stands. Two replicas counting the same row meet on its unique key and both counts are kept.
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

    public async Task RecordAsync(SearchParameters parameters, SearchQuery query, SearchResult result,
        CancellationToken ct)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        if (result.Results.Count > 0 || IsNarrowed(query)) return;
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
            await CountAsync(normalizedQuery, LocalityOf(query, result, vocabulary), writeTimeout.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // perf/run.sh counts "Could not count a search" to fail a perf run that skipped counting.
            logger.LogWarning(exception, "Could not count a search that found nothing");
        }
    }

    /// <summary>
    /// Whether a filter, a manual radius or turning the radius ladder off (which keeps the search at its first ring,
    /// like a manual radius) narrowed the search: its query may well find something without them, so counting it
    /// would report a gap that isn't one (ST-033 search-relevance review). A sort narrows nothing. Every
    /// <see cref="SearchFilters"/> property must be listed here; a unit test fails when one isn't.
    /// </summary>
    internal static bool IsNarrowed(SearchQuery query)
    {
        var filters = query.Filters;
        return query.RadiusKm is not null || !query.AutoExpand || filters.CategoryId is not null
            || filters.ResultKinds.Count > 0
            || filters.PriceTypes.Count > 0 || filters.MinPrice is not null || filters.MaxPrice is not null
            || filters.MinRating is not null || filters.InStockOnly || filters.VerifiedOnly;
    }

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

    private async Task CountAsync(string normalizedQuery, Guid? localityId, CancellationToken ct)
    {
        var searchedAt = clock.UtcNow;
        var parameters = new DynamicParameters(new { id = ids.NewId(), normalizedQuery, localityId, searchedAt });
        // Dapper has no mapping for DateOnly; Npgsql writes it as a date once the type is given.
        parameters.Add("day", IndianDayOf(searchedAt), DbType.Date);
        await using var connection = await database.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.zero_result_searches
              (id, day, normalized_query, locality_id, search_count, last_searched_at)
            VALUES (@id, @day, @normalizedQuery, @localityId, 1, @searchedAt)
            ON CONFLICT (day, normalized_query, locality_id) DO UPDATE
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
