using System.Globalization;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The sitemap's category × locality pairs ("Search:Sitemap", ST-042, architect review §11 q2). Provisional values.
/// </summary>
public sealed class SitemapPairOptions
{
    public const string Section = "Search:Sitemap";

    /// <summary>
    /// Design ST-042 §5, the 3-result rule: a pair with fewer first-party branches is left out of the sitemap, and
    /// its page is <c>noindex</c>.
    /// </summary>
    public int MinimumFirstPartyCount { get; set; } = 3;

    /// <summary>The daily count's statement timeout: past it the job fails and runs again the next day.</summary>
    public int RefreshTimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// The most pairs one answer lists, the largest first: one sitemap file holds 50 000 URLs, and the web adds the
    /// home, category and profile pages beside them.
    /// </summary>
    public int MaxListedPairs { get; set; } = 40_000;

    public void EnsureValid()
    {
        if (MinimumFirstPartyCount <= 0)
            throw new InvalidOperationException($"{Section}:MinimumFirstPartyCount must be greater than 0.");
        if (RefreshTimeoutSeconds <= 0)
            throw new InvalidOperationException($"{Section}:RefreshTimeoutSeconds must be greater than 0.");
        if (MaxListedPairs <= 0)
            throw new InvalidOperationException($"{Section}:MaxListedPairs must be greater than 0.");
    }
}

/// <summary>
/// ARC-04.8 daily: rewrites <c>search.sitemap_category_localities</c> in the job's transaction, so readers see the
/// old pairs until it commits. Migration 0044 defines when a branch is in a category and in a locality. Two workers
/// run it one after the other (the job's row), and the second writes the same pairs.
/// </summary>
public sealed class SitemapPairRefreshJob(IClock clock, SitemapPairOptions options) : IJobHandler
{
    public const string JobTypeName = "search.sitemap-pairs-refresh";

    public static readonly RecurringJob Schedule = new(JobTypeName, TimeSpan.FromDays(1));

    // The coverage join scans the searchable service-area documents once per locality: there is no coverage index
    // since 0025 (location cells replaced it), and one would cost every document write (search speed first). It runs
    // once a day under the statement timeout; measure it at Bengaluru scale before ST-084 (developer notes).
    // Only searchable documents of public branches count, as a search shows them (hydration drops a branch that is no
    // longer public, ST-040); the branch's own locality comes from Provider's public view.
    private const string RefreshSql = """
        SELECT set_config('statement_timeout', @timeout, true);
        DELETE FROM search.sitemap_category_localities;
        WITH branch_categories AS (
          SELECT DISTINCT doc.branch_id, ancestor.ancestor_id AS category_id
          FROM search.search_documents doc
          CROSS JOIN LATERAL unnest(doc.category_ids) AS document_category(id)
          JOIN taxonomy.v_public_category_ancestors ancestor ON ancestor.category_id = document_category.id
          WHERE doc.is_searchable
            AND EXISTS (SELECT 1 FROM provider.v_public_branches branch WHERE branch.branch_id = doc.branch_id)
        ),
        branch_localities AS (
          SELECT branch.branch_id, branch.locality_id
          FROM provider.v_public_branches branch
          WHERE branch.locality_id IS NOT NULL
          UNION
          SELECT doc.branch_id, locality.locality_id
          FROM search.search_documents doc
          JOIN taxonomy.v_public_localities locality ON ST_Covers(doc.coverage, locality.centroid)
          WHERE doc.is_searchable AND doc.coverage IS NOT NULL
        )
        INSERT INTO search.sitemap_category_localities (category_id, locality_id, first_party_count, refreshed_at)
        SELECT category.category_id, place.locality_id, count(*), @now
        FROM branch_categories category
        JOIN branch_localities place ON place.branch_id = category.branch_id
        GROUP BY category.category_id, place.locality_id
        HAVING count(*) >= @minimumCount;
        """;

    public string JobType => JobTypeName;

    public Task HandleAsync(JobExecution job, CancellationToken ct) =>
        job.Connection.ExecuteAsync(new CommandDefinition(RefreshSql,
            new
            {
                timeout = string.Create(CultureInfo.InvariantCulture, $"{options.RefreshTimeoutSeconds}s"),
                now = clock.UtcNow,
                minimumCount = options.MinimumFirstPartyCount
            },
            job.Transaction, cancellationToken: ct));
}

/// <summary>A category × locality page the sitemap lists, by the slugs of its path (DEC-041).</summary>
public sealed record SitemapPair(string CategorySlug, string LocalitySlug, int FirstPartyCount);

/// <summary>
/// <c>GET /v1/sitemap/category-localities</c>: the pairs ordered by slug, and when they were counted (null when there
/// are no pairs).
/// </summary>
public sealed record SitemapPairsResponse(IReadOnlyList<SitemapPair> Items, DateTimeOffset? RefreshedAt);

/// <summary>One counted area of a category, its name in the asked language (DEC-043, design ST-042 §15).</summary>
public sealed record CategoryArea(string LocalitySlug, string LocalityName, int FirstPartyCount);

/// <summary>
/// <c>GET /v1/sitemap/category-localities/{categorySlug}</c>: the category's counted areas, most places first, and
/// when they were counted (null when there are none).
/// </summary>
public sealed record CategoryAreasResponse(IReadOnlyList<CategoryArea> Items, DateTimeOffset? RefreshedAt);

/// <summary>
/// Reads the counted pairs and names them by slug from the cached taxonomy (ARC-01.4). A pair of a category the
/// taxonomy doesn't show (inactive, or under an inactive parent or cluster) is left out.
/// </summary>
public sealed class SitemapPairReader(
    IDbConnectionFactory database, ISearchVocabularySource vocabularySource, SitemapPairOptions options)
{
    private const string PairsSql = """
        SELECT category_id AS categoryId, locality_id AS localityId, first_party_count AS firstPartyCount,
               refreshed_at AS refreshedAt
        FROM search.sitemap_category_localities
        ORDER BY first_party_count DESC, category_id, locality_id
        LIMIT @limit
        """;

    // At most one row per locality (the primary key starts with category_id), so no limit or paging (design §16).
    private const string CategoryPairsSql = """
        SELECT locality_id AS localityId, first_party_count AS firstPartyCount, refreshed_at AS refreshedAt
        FROM search.sitemap_category_localities
        WHERE category_id = @categoryId
        """;

    public async Task<SitemapPairsResponse> ReadAsync(CancellationToken ct)
    {
        var query = new CommandDefinition(PairsSql, new { limit = options.MaxListedPairs }, cancellationToken: ct);
        List<PairRow> rows;
        await using (var connection = await database.OpenAsync(ct))
            rows = (await connection.QueryAsync<PairRow>(query)).ToList();

        var vocabulary = await vocabularySource.GetAsync(ct);
        var categorySlugs = vocabulary.Categories.ToDictionary(category => category.Id, category => category.Slug);
        var localitySlugs = vocabulary.Localities.ToDictionary(locality => locality.Id, locality => locality.Slug);
        var items = rows
            .Where(row => categorySlugs.ContainsKey(row.CategoryId) && localitySlugs.ContainsKey(row.LocalityId))
            .Select(row => new SitemapPair(categorySlugs[row.CategoryId], localitySlugs[row.LocalityId],
                row.FirstPartyCount))
            .OrderBy(pair => pair.CategorySlug, StringComparer.Ordinal)
            .ThenBy(pair => pair.LocalitySlug, StringComparer.Ordinal)
            .ToList();
        return new SitemapPairsResponse(items, RefreshedAtOf(rows.Select(row => row.RefreshedAt)));
    }

    /// <summary>
    /// The counted areas of the category with this slug (any case, as the taxonomy's slug lookup), named in
    /// <paramref name="locale"/> with the English name when there is no Kannada one (D013); null, without reading the
    /// table, when the taxonomy doesn't show such a category. An area the vocabulary doesn't have is left out.
    /// </summary>
    public async Task<CategoryAreasResponse?> ReadCategoryAsync(string categorySlug, string locale,
        CancellationToken ct)
    {
        var vocabulary = await vocabularySource.GetAsync(ct);
        var category = vocabulary.Categories.FirstOrDefault(candidate =>
            string.Equals(candidate.Slug, categorySlug, StringComparison.OrdinalIgnoreCase));
        if (category is null) return null;

        var query = new CommandDefinition(CategoryPairsSql, new { categoryId = category.Id }, cancellationToken: ct);
        List<CategoryPairRow> rows;
        await using (var connection = await database.OpenAsync(ct))
            rows = (await connection.QueryAsync<CategoryPairRow>(query)).ToList();

        var localities = vocabulary.Localities.ToDictionary(locality => locality.Id);
        var items = rows
            .Where(row => localities.ContainsKey(row.LocalityId))
            .Select(row => (Count: row.FirstPartyCount, Locality: localities[row.LocalityId]))
            .OrderByDescending(area => area.Count)
            .ThenBy(area => area.Locality.Slug, StringComparer.Ordinal)
            .Select(area => new CategoryArea(
                area.Locality.Slug, SearchCards.NameIn(locale, area.Locality.NameEn, area.Locality.NameKn), area.Count))
            .ToList();
        return new CategoryAreasResponse(items, RefreshedAtOf(rows.Select(row => row.RefreshedAt)));
    }

    /// <summary>When the pairs were counted (the job writes one time for all), or null when there are none.</summary>
    private static DateTimeOffset? RefreshedAtOf(IEnumerable<DateTime> refreshedAt)
    {
        var latest = refreshedAt.DefaultIfEmpty().Max();
        return latest == default ? null : new DateTimeOffset(DateTime.SpecifyKind(latest, DateTimeKind.Utc));
    }

    private sealed record PairRow(Guid CategoryId, Guid LocalityId, int FirstPartyCount, DateTime RefreshedAt);

    private sealed record CategoryPairRow(Guid LocalityId, int FirstPartyCount, DateTime RefreshedAt);
}

/// <summary>
/// The sitemap's pairs for the web (ST-042), open to guests (ID-01.1): ids are public and counts are aggregates, with
/// no point, contact or branch in them. They change once a day, so clients and the CDN keep them for an hour.
/// </summary>
public static class SitemapPairEndpoints
{
    public const int CacheSeconds = 3600;

    /// <summary>
    /// A category slug the taxonomy doesn't show (03 §4.2 <c>not_found</c>), as the slug lookups answer.
    /// </summary>
    public static readonly Error CategoryNotFound = new(ErrorCodes.NotFound, "Category not found.", 404);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/v1/sitemap/category-localities", GetPairsAsync).WithTags("Sitemap")
            .WithName("GetSitemapCategoryLocalities").AllowAnonymous().Produces<SitemapPairsResponse>();
        // DEC-043: a category's city page lists its counted areas, and each area page reads its count here.
        app.MapGet("/v1/sitemap/category-localities/{categorySlug}", GetCategoryAreasAsync).WithTags("Sitemap")
            .WithName("GetSitemapCategoryAreas").AllowAnonymous().Produces<CategoryAreasResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> GetPairsAsync(HttpContext context, SitemapPairReader reader)
    {
        var pairs = await reader.ReadAsync(context.RequestAborted);
        context.Response.Headers.CacheControl = $"public, max-age={CacheSeconds}";
        return Results.Ok(pairs);
    }

    private static async Task<IResult> GetCategoryAreasAsync(string categorySlug, string? lang, HttpContext context,
        SitemapPairReader reader)
    {
        var areas = await reader.ReadCategoryAsync(categorySlug, lang == "kn" ? "kn" : "en", context.RequestAborted);
        if (areas is null) return Problems.ToResult(context, CategoryNotFound);
        context.Response.Headers.CacheControl = $"public, max-age={CacheSeconds}";
        return Results.Ok(areas);
    }
}
