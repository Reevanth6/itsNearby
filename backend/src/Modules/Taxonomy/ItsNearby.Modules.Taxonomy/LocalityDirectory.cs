using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>
/// API-20.7: Bengaluru localities for manual location (LOC-01, LOC-01.5), matched by English and Kannada name,
/// alias or a close spelling (pg_trgm).
/// </summary>
public sealed class LocalityDirectory(IDbConnectionFactory database, TaxonomyOptions options)
{
    private const int MaxResults = 20;

    private const string SearchSql = """
        SELECT l.id,
               CASE WHEN @lang = 'kn' AND l.name_kn IS NOT NULL THEN l.name_kn ELSE l.name_en END AS name,
               ST_Y(l.centroid::geometry) AS lat, ST_X(l.centroid::geometry) AS lon
        FROM taxonomy.localities l
        WHERE @q = ''
           OR l.name_en ILIKE '%' || @q || '%'
           OR l.name_kn ILIKE '%' || @q || '%'
           OR EXISTS (SELECT 1 FROM unnest(l.aliases) a WHERE a ILIKE '%' || @q || '%')
           OR similarity(l.name_en, @q) >= @threshold
        ORDER BY similarity(l.name_en, @q) DESC, l.name_en
        LIMIT @limit
        """;

    /// <summary>Up to 20 localities matching <paramref name="query"/>; an empty query lists the first 20.</summary>
    public async Task<IReadOnlyList<LocalityItem>> SearchAsync(string query, string lang, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<LocalityRow>(new CommandDefinition(SearchSql,
            new { q = query, lang, limit = MaxResults, threshold = options.MisspellingThreshold },
            cancellationToken: ct));
        return rows.Select(row => new LocalityItem(row.Id, row.Name, new Coordinates(row.Lat, row.Lon))).ToList();
    }

    private sealed record LocalityRow(Guid Id, string Name, double Lat, double Lon);
}
