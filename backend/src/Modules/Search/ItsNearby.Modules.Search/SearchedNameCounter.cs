using System.Data;
using System.Net;
using Dapper;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// ST-037 (DEC-027 item 2): an answered, typed first page that the API understood as a category or a brand adds one to
/// <c>search.searched_names</c> for that name, its Indian day and its locality, picked as the zero-result count picks
/// it. Searches that found nothing count too (owner, 2026-12-12). Anonymous (ANA-01.1): no user, session, device,
/// address, point, typed text or time of day. An address counts once a day per name and locality
/// (<see cref="DailyAddressCheck"/>). Best effort (<see cref="BestEffortWriter"/>, DEC-025 item 2): search comes first.
/// </summary>
internal sealed class SearchedNameCounter(
    BestEffortWriter writer, IIdGenerator ids, IClock clock, QueryVocabularyCache vocabularies,
    ZeroResultLog places, SearchOptions options, ILogger<SearchedNameCounter> logger)
{
    /// <summary>The longest brand name the table keeps (0031's CHECK).</summary>
    internal const int MaxBrandNameLength = 100;

    /// <summary>perf/lib/log-readers.sh counts "Could not count a search": keep the start of this text.</summary>
    private const string NotCounted = "Could not count a search for a catalog name";

    private const string CategoryKind = "CATEGORY";
    private const string BrandKind = "BRAND";

    /// <summary>
    /// The rows go in one fixed order (kind, then name), so two replicas upserting the same two rows can't each hold
    /// one and wait for the other (architect review, finding 1; CS-45). Both meet on the unique key, and both counts
    /// are kept.
    /// </summary>
    private const string CountSql = """
        INSERT INTO search.searched_names (id, day, locality_id, name_kind, category_id, brand_name, search_count)
        SELECT name.id, @day, @localityId, name.kind, name.category_id, name.brand_name, 1
        FROM unnest(@ids::uuid[], @kinds::text[], @categoryIds::uuid[], @brandNames::text[])
          AS name(id, kind, category_id, brand_name)
        ORDER BY name.kind, name.category_id, name.brand_name
        ON CONFLICT (day, locality_id, name_kind, category_id, brand_name) DO UPDATE
          SET search_count = searched_names.search_count + 1
        """;

    private readonly DailyAddressCheck addresses = new(options.SearchedNames.MaxAddressesPerDay);

    public async Task RecordAsync(IPAddress? address, SearchParameters parameters, SearchQuery query,
        SearchResult result, CancellationToken ct)
    {
        if (query.Q.Length == 0 || parameters.Cursor is not null || parameters.SearchStateId is not null) return;
        var day = ZeroResultLog.IndianDayOf(clock.UtcNow);
        var localityId = places.LocalityOf(query, result, vocabularies.Latest);
        var names = NamesOf(result.Query)
            .Where(name => addresses.IsFirstToday(day, address, KeyOf(name, localityId)))
            .OrderBy(name => name.Kind, StringComparer.Ordinal).ToList();
        if (names.Count == 0) return;
        var row = RowOf(day, localityId, names);
        await writer.WriteAsync(BestEffortWork.SearchedName, NotCounted, logger, (connection, limit) =>
            connection.ExecuteAsync(new CommandDefinition(CountSql, row, cancellationToken: limit)), ct);
    }

    /// <summary>
    /// The catalog names the search was understood as: its applied category and its brand (canonical, never the typed
    /// words). A "Did you mean" suggestion isn't applied and isn't counted (SRCH-03.2); nor is a brand name longer
    /// than the table keeps.
    /// </summary>
    internal static IEnumerable<SearchedName> NamesOf(QuerySummary summary)
    {
        if (summary.InterpretedCategory is { } category) yield return new SearchedName(CategoryKind, category.Id, null);
        if (summary.InterpretedBrand is { } brand && brand.Name.Length is > 0 and <= MaxBrandNameLength)
            yield return new SearchedName(BrandKind, null, brand.Name);
    }

    internal static string KeyOf(SearchedName name, Guid? localityId) =>
        $"{name.Kind}|{name.CategoryId}|{name.BrandName}|{localityId}";

    private DynamicParameters RowOf(DateOnly day, Guid? localityId, IReadOnlyList<SearchedName> names)
    {
        var row = new DynamicParameters(new
        {
            localityId,
            ids = names.Select(_ => ids.NewId()).ToArray(),
            kinds = names.Select(name => name.Kind).ToArray(),
            categoryIds = names.Select(name => name.CategoryId).ToArray(),
            brandNames = names.Select(name => name.BrandName).ToArray()
        });
        // Dapper has no mapping for DateOnly; Npgsql writes it as a date once the type is given.
        row.Add("day", day, DbType.Date);
        return row;
    }

    internal sealed record SearchedName(string Kind, Guid? CategoryId, string? BrandName);
}
