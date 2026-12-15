using System.Data;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The query string of <c>GET /v1/admin/search/zero-results</c>: Indian calendar days, both included.
/// </summary>
public sealed class ZeroResultReportParameters
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? LocalityId { get; set; }

    /// <summary>True: only searches narrowed by a filter; false: only searches without one; absent: both.</summary>
    public bool? Filtered { get; set; }

    public int? Limit { get; set; }
    public string? Lang { get; set; }
}

/// <summary>
/// A query that found nothing, in one locality (or none) and with one set of filters (<c>[]</c>: none), over the
/// report's days. Filters are named, never valued, as <see cref="ZeroResultLog.FilterNames"/> lists them (DEC-020
/// item 7). <see cref="LocalityHidden"/>: the searches had localities, left out because there were too few of them or
/// the range was too short to show one (DEC-026 item 11, security review ST-037 S-1); such rows of one query and
/// filters are added up into one.
/// </summary>
public sealed record ZeroResultQuery(
    string NormalizedQuery, Guid? LocalityId, string? LocalityName, bool LocalityHidden, IReadOnlyList<string> Filters,
    long SearchCount, DateTimeOffset LastSearchedAt);

/// <summary>The report: the days it covers and the queries, most searched first.</summary>
public sealed record ZeroResultReportResponse(DateOnly From, DateOnly To, IReadOnlyList<ZeroResultQuery> Items);

/// <summary>
/// DEC-020 part 4: the queries that found nothing most often, by locality and filters, over a date range (the last
/// <see cref="SearchZeroResultOptions.ReportDefaultDays"/> days by default, at most
/// <see cref="SearchZeroResultOptions.ReportMaxDays"/>, which the log keeps). A top list, not a paged one: at most
/// <see cref="SearchZeroResultOptions.ReportMaxLimit"/> rows. Locality names come from the query vocabulary.
/// </summary>
internal sealed class ZeroResultReport(
    IDbConnectionFactory database, IClock clock, QueryVocabularyCache vocabularies, SearchOptions options)
{
    public async Task<Result<ZeroResultReportResponse>> ReadAsync(ZeroResultReportParameters parameters,
        CancellationToken ct)
    {
        var settings = options.ZeroResults;
        var to = parameters.To ?? ZeroResultLog.IndianDayOf(clock.UtcNow);
        var from = parameters.From ?? to.AddDays(1 - settings.ReportDefaultDays);
        var limit = parameters.Limit ?? settings.ReportDefaultLimit;
        if (Invalid(from, to, limit, parameters.LocalityId) is { } error)
            return Result<ZeroResultReportResponse>.Fail(error);

        var localitiesShown = DaysIn(from, to) >= settings.ReportMinimumDaysForLocalities;
        var queryParameters = new DynamicParameters(new
        {
            parameters.LocalityId,
            parameters.Filtered,
            limit,
            localitiesShown,
            minimumCount = settings.ReportMinimumCount
        });
        queryParameters.Add("from", from, DbType.Date);
        queryParameters.Add("to", to, DbType.Date);
        IEnumerable<ReportRow> rows;
        // Closed before the vocabulary is awaited (CS-40): the rows are already read (Dapper buffers them).
        await using (var connection = await database.OpenAsync(ct))
        {
            rows = await connection.QueryAsync<ReportRow>(new CommandDefinition("""
            WITH by_locality AS (
              SELECT normalized_query, locality_id, filters, sum(search_count) AS search_count,
                     max(last_searched_at) AS last_searched_at
              FROM search.zero_result_searches
              WHERE day BETWEEN @from AND @to AND (@localityId::uuid IS NULL OR locality_id = @localityId)
                AND (@filtered::boolean IS NULL OR (cardinality(filters) > 0) = @filtered)
              GROUP BY normalized_query, locality_id, filters
            ), shown AS (
              SELECT normalized_query, filters, search_count, last_searched_at,
                     locality_id IS NOT NULL AND NOT (@localitiesShown AND search_count >= @minimumCount)
                       AS locality_hidden,
                     locality_id
              FROM by_locality
            )
            SELECT normalized_query AS NormalizedQuery,
                   CASE WHEN locality_hidden THEN NULL ELSE locality_id END AS LocalityId,
                   locality_hidden AS LocalityHidden, filters AS Filters,
                   sum(search_count) AS SearchCount, max(last_searched_at) AS LastSearchedAtUtc
            FROM shown
            -- Under a locality filter a row's locality is known anyway, so a hidden one is left out.
            WHERE NOT (@localityId::uuid IS NOT NULL AND locality_hidden)
            GROUP BY normalized_query, CASE WHEN locality_hidden THEN NULL ELSE locality_id END, locality_hidden,
                     filters
            ORDER BY SearchCount DESC, NormalizedQuery, LocalityId, LocalityHidden, Filters
            LIMIT @limit
            """, queryParameters, cancellationToken: ct));
        }
        var vocabulary = await vocabularies.GetAsync(ct);
        var isKannada = SearchRequestReader.LangOf(parameters.Lang) == "kn";
        var items = rows.Select(row => new ZeroResultQuery(row.NormalizedQuery, row.LocalityId,
            NameOf(vocabulary, row.LocalityId, isKannada), row.LocalityHidden, row.Filters, row.SearchCount,
            new DateTimeOffset(row.LastSearchedAtUtc, TimeSpan.Zero))).ToList();
        return Result<ZeroResultReportResponse>.Ok(new ZeroResultReportResponse(from, to, items));
    }

    private Error? Invalid(DateOnly from, DateOnly to, int limit, Guid? localityId)
    {
        var settings = options.ZeroResults;
        if (from > to) return Validation("from must not be after to.");
        if (DaysIn(from, to) > settings.ReportMaxDays)
            return Validation($"The date range must be at most {settings.ReportMaxDays} days.");
        // A short range shows no locality (S-1), and a locality filter would name it.
        if (localityId is not null && DaysIn(from, to) < settings.ReportMinimumDaysForLocalities)
            return Validation(
                $"A localityId needs a date range of at least {settings.ReportMinimumDaysForLocalities} days.");
        return limit is < 1 || limit > settings.ReportMaxLimit
            ? Validation($"limit must be from 1 to {settings.ReportMaxLimit}.")
            : null;
    }

    private static int DaysIn(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber + 1;

    private static Error Validation(string message) => new(ErrorCodes.ValidationFailed, message, 400);

    /// <summary>A locality the taxonomy no longer has keeps its id and no name.</summary>
    private static string? NameOf(QueryVocabulary vocabulary, Guid? localityId, bool isKannada) =>
        localityId is { } id && vocabulary.LocalitiesById.TryGetValue(id, out var locality)
            ? (isKannada ? locality.NameKn ?? locality.NameEn : locality.NameEn)
            : null;

    /// <summary>A class, not a positional record: Dapper can't pass a <c>text[]</c> column to a constructor.</summary>
    private sealed class ReportRow
    {
        public string NormalizedQuery { get; init; } = "";
        public Guid? LocalityId { get; init; }
        public bool LocalityHidden { get; init; }
        public string[] Filters { get; init; } = [];
        public long SearchCount { get; init; }
        public DateTime LastSearchedAtUtc { get; init; }
    }
}
