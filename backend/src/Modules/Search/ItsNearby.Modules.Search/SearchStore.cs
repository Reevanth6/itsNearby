using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>A category the query names, with every category below it, and how sure the match is (SRCH-03.3).</summary>
internal sealed record PlannedCategory(Guid Id, double Confidence);

/// <summary>
/// What retrieval looks for (01 §3.2 steps 9–10), built from the query's interpretation and the request. Each keyword
/// is a list of forms, any of which matches (joined/split, synonyms, the other script, a unit written apart).
/// </summary>
internal sealed record SearchPlan
{
    public required double OriginLat { get; init; }

    public required double OriginLon { get; init; }

    public required IReadOnlyList<IReadOnlyList<string>> Keywords { get; init; }

    /// <summary>The keywords as one text, for trigram similarity to titles (typos, 07 SD-5).</summary>
    public required string KeywordText { get; init; }

    public required IReadOnlyList<PlannedCategory> Categories { get; init; }

    /// <summary>The <c>categoryId</c> filter's tree; empty for none.</summary>
    public required IReadOnlyList<Guid> FilterCategoryIds { get; init; }

    public required SearchFilters Filters { get; init; }

    /// <summary>Stock windows of categories whose window isn't the default (inStockOnly, 01 §3.5).</summary>
    public required IReadOnlyDictionary<Guid, TimeSpan> StockWindows { get; init; }

    public required TimeSpan DefaultStockWindow { get; init; }

    /// <summary>The moment validity and stock freshness are judged at.</summary>
    public required DateTimeOffset Now { get; init; }

    /// <summary>Nothing to match (a category browse, or a query of only a place): every document matches.</summary>
    public bool IsBrowse => Keywords.Count == 0 && Categories.Count == 0;

    public bool IncludesOffers =>
        Filters.ResultKinds.Count == 0 || Filters.ResultKinds.Contains(ResultKind.ExactOffer);

    public bool IncludesBranches => Filters.ResultKinds.Count == 0
        || Filters.ResultKinds.Any(kind => kind is ResultKind.Provider or ResultKind.PotentialSeller);
}

/// <summary>One ring of the probe (07 SR-2): its radius and its capped counts.</summary>
internal sealed record RingCount(int RadiusKm, int FirstPartyCount, int ExactCount);

/// <summary>
/// A document within the radius that matches the query: what ranking and the card need (07 SD-1). Timestamps are read
/// as UTC <see cref="DateTime"/>s, as Npgsql returns timestamptz.
/// </summary>
internal sealed record SearchCandidate
{
    public Guid Id { get; init; }
    public required string DocKind { get; init; }
    public Guid BranchId { get; init; }
    public Guid BusinessId { get; init; }
    public Guid? CatalogItemId { get; init; }
    public Guid[] CategoryIds { get; init; } = [];
    public required string LocationType { get; init; }

    /// <summary>Only when the storefront point is within the radius (STOREFRONT, HYBRID).</summary>
    public double? DistanceKm { get; init; }

    /// <summary>The service area covers the origin (SERVICE_AREA_ONLY, HYBRID).</summary>
    public bool CoversOrigin { get; init; }

    public double? CoverageAreaKm2 { get; init; }
    public required string Title { get; init; }
    public string? TitleKn { get; init; }
    public string? Brand { get; init; }
    public string? Model { get; init; }
    public string? PriceType { get; init; }
    public decimal? PriceAmount { get; init; }
    public DateTime? PriceConfirmedAt { get; init; }
    public string? StockStatus { get; init; }
    public DateTime? StockConfirmedAt { get; init; }
    public DateTime? ServiceConfirmedAt { get; init; }
    public bool IsVerifiedProvider { get; init; }
    public decimal? RatingAvg { get; init; }
    public int ReviewCount { get; init; }
    public required string ManagementStatus { get; init; }
    public double QualityScore { get; init; }

    /// <summary>The match feature (07 §4.5 f_match), from <see cref="SearchMatchScores"/>.</summary>
    public double MatchScore { get; init; }

    /// <summary>Every keyword is in the title, brand or model: for a branch, its name was searched.</summary>
    public bool MatchesTitle { get; init; }
}

/// <summary>Search documents for the probe and for ranking (07 SR-2); a fake in unit tests.</summary>
internal interface ISearchDocumentStore
{
    /// <summary>For each radius, the first-party matches and exact offers of the minimum relevance, capped.</summary>
    Task<IReadOnlyList<RingCount>> ProbeAsync(SearchPlan plan, IReadOnlyList<int> radiiKm, CancellationToken ct);

    /// <summary>The best <see cref="SearchOptions.RankCandidateLimit"/> matches within the radius, by match.</summary>
    Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(SearchPlan plan, int radiusKm, CancellationToken ct);
}

/// <summary>
/// The Postgres search (ADR-05) over <c>search.search_documents</c> (07 §3–§4). Queries are written so the planner can
/// combine the text, trigram and category GIN indexes with the GiST location indexes (07 SR-3): every match and place
/// condition is an indexable predicate on the document's own columns, and the query's tsquery is an uncorrelated
/// scalar subquery (an init plan, so the GIN index can use it). The SQL is put together from constant fragments; every
/// value is a parameter.
/// </summary>
internal sealed class PostgresSearchDocumentStore(IDbConnectionFactory database, SearchOptions options)
    : ISearchDocumentStore
{
    private const string Origin = "ST_SetSRID(ST_MakePoint(@originLon, @originLat), 4326)::geography";

    /// <summary>
    /// Each keyword's forms OR-ed, the keywords AND-ed (aggregates from migration 0019). Null when there are none.
    /// </summary>
    private const string Keywords = """
        (SELECT search.tsquery_all(keyword.forms)
         FROM (SELECT search.tsquery_any(phraseto_tsquery('public.itsnearby_simple', form.text)) AS forms
               FROM jsonb_array_elements(@keywords::jsonb) WITH ORDINALITY AS keyword(forms, position)
               CROSS JOIN LATERAL jsonb_array_elements_text(keyword.forms) AS form(text)
               GROUP BY keyword.position) AS keyword)
        """;

    /// <summary>
    /// 03 §3.13 and SRCH-X1: searchable, not expired (checked again at query time for index lag), and matching the
    /// query, its similar titles or its categories, or anything for a browse. Then the filters (01 §3.5).
    /// </summary>
    private const string Matches = $"""
        d.is_searchable AND (d.valid_until IS NULL OR d.valid_until > @now)
        AND (@isBrowse OR d.tsv @@ {Keywords} OR (@keywordText <> '' AND @keywordText <% d.trigram_text)
             OR d.category_ids && @categoryIds::uuid[])
        AND (cardinality(@filterCategoryIds::uuid[]) = 0 OR d.category_ids && @filterCategoryIds::uuid[])
        AND (@includesOffers OR d.doc_kind <> '{DocKinds.Offer}')
        AND (@includesBranches OR d.doc_kind <> '{DocKinds.Branch}')
        AND (cardinality(@priceTypes::text[]) = 0 OR d.price_type = ANY(@priceTypes::text[]))
        AND ((@minPrice::numeric IS NULL AND @maxPrice::numeric IS NULL)
             OR (d.price_type IN ('{SearchDocumentValues.FixedPrice}', '{SearchDocumentValues.StartingAtPrice}')
                 AND d.price_amount >= coalesce(@minPrice::numeric, 0)
                 AND d.price_amount <= coalesce(@maxPrice::numeric, d.price_amount)))
        AND (@minRating::numeric IS NULL OR d.rating_avg >= @minRating::numeric)
        AND (NOT @verifiedOnly OR d.is_verified_provider)
        AND (NOT @inStockOnly OR (d.doc_kind = '{DocKinds.Offer}'
             AND d.management_status = '{SearchDocumentValues.Managed}'
             AND d.stock_status IN ('{SearchDocumentValues.InStock}', '{SearchDocumentValues.LowStock}')
             AND d.stock_confirmed_at >= @now - make_interval(secs => coalesce((
               SELECT min(coalesce(stock_window.seconds, @defaultStockSeconds))
               FROM unnest(d.category_ids) AS document_category(id)
               LEFT JOIN unnest(@stockCategoryIds::uuid[], @stockWindowSeconds::float8[])
                 AS stock_window(id, seconds) ON stock_window.id = document_category.id), @defaultStockSeconds))))
        """;

    /// <summary>
    /// 07 SD-2/SD-3: a storefront within the radius (spherical, SQ-2), or a service area covering the origin.
    /// </summary>
    private const string WithinRadius = $"""
        (ST_DWithin(d.public_point, {Origin}, @radiusMeters, false) OR ST_Covers(d.coverage, {Origin}))
        """;

    /// <summary>
    /// The match feature (<see cref="SearchMatchScores"/>) and whether every keyword is in the title text.
    /// </summary>
    private const string Relevance = $$"""
        CROSS JOIN LATERAL (SELECT {{Keywords}} AS keywords) AS query
        CROSS JOIN LATERAL (SELECT
            greatest(
              CASE WHEN query.keywords IS NULL THEN 0
                   WHEN ts_filter(d.tsv, '{a}') @@ query.keywords THEN @titleScore
                   WHEN d.tsv @@ query.keywords THEN @textScore
                   ELSE 0 END,
              CASE WHEN @keywordText <> '' AND @keywordText <% d.trigram_text
                   THEN word_similarity(@keywordText, d.trigram_text) * @similarScale ELSE 0 END,
              coalesce((SELECT max(category.confidence)
                        FROM unnest(@categoryIds::uuid[], @categoryConfidences::float8[]) AS category(id, confidence)
                        WHERE category.id = ANY(d.category_ids)), 0) * @categoryScale,
              CASE WHEN @isBrowse THEN @browseScore ELSE 0 END) AS score,
            coalesce(ts_filter(d.tsv, '{a}') @@ query.keywords, false) AS matches_title) AS relevance
        """;

    /// <summary>
    /// 07 SR-2 steps 1–2 in one pass: the relevant matches (relevance at least <c>MinRelevance</c>) within the largest
    /// ring are found once, each with its reach (0 m when its service area covers the origin, else its storefront
    /// distance), and every ring is counted from that set, capped at <c>MinCount</c> and <c>MinExact</c>. Counting
    /// each ring with its own scan let the planner start from the location index and test the text match on every
    /// document in the ring: over a second on 40,000 documents, so every search fell back (SR-7).
    /// </summary>
    private const string ProbeSql = $"""
        WITH matched AS MATERIALIZED (
          SELECT d.doc_kind,
            CASE WHEN ST_Covers(d.coverage, {Origin}) THEN 0
                 ELSE ST_Distance(d.public_point, {Origin}, false) END AS reach_meters
          FROM search.search_documents d {Relevance}
          WHERE {Matches} AND {WithinRadius} AND relevance.score >= @minRelevance)
        SELECT ring.km AS radiusKm,
          (SELECT least(count(*), @minCount) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0)::int AS firstPartyCount,
          (SELECT least(count(*), @minExact) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0 AND matched.doc_kind = '{DocKinds.Offer}')::int AS exactCount
        FROM unnest(@radiiKm::int[]) AS ring(km)
        ORDER BY ring.km
        """;

    private const string CandidatesSql = $"""
        SELECT d.id, d.doc_kind AS docKind, d.branch_id AS branchId, d.business_id AS businessId,
          d.catalog_item_id AS catalogItemId, d.category_ids AS categoryIds, d.location_type AS locationType,
          storefront.distance_km AS distanceKm,
          coalesce(ST_Covers(d.coverage, {Origin}), false) AS coversOrigin,
          d.coverage_area_km2::float8 AS coverageAreaKm2, d.title, d.title_kn AS titleKn, d.brand, d.model,
          d.price_type AS priceType, d.price_amount AS priceAmount, d.price_confirmed_at AS priceConfirmedAt,
          d.stock_status AS stockStatus, d.stock_confirmed_at AS stockConfirmedAt,
          d.service_confirmed_at AS serviceConfirmedAt, d.is_verified_provider AS isVerifiedProvider,
          d.rating_avg AS ratingAvg, d.review_count AS reviewCount, d.management_status AS managementStatus,
          d.quality_score::float8 AS qualityScore, relevance.score AS matchScore,
          relevance.matches_title AS matchesTitle
        FROM search.search_documents d {Relevance}
        CROSS JOIN LATERAL (SELECT CASE WHEN ST_DWithin(d.public_point, {Origin}, @radiusMeters, false)
            THEN ST_Distance(d.public_point, {Origin}, false) / 1000 END AS distance_km) AS storefront
        WHERE {Matches} AND {WithinRadius}
        -- For the relevance sort the cut orders as ranking does (07 SR-2 step 3): offers first, the tier they can
        -- reach; then the match; then distance, a service area covering the origin counting as 0 km. The DISTANCE
        -- and PRICE_LOW sorts use the same cut (ST-034 makes it follow the sort's key).
        ORDER BY d.doc_kind = '{DocKinds.Offer}' DESC, relevance.score DESC, coalesce(storefront.distance_km, 0), d.id
        LIMIT @candidateLimit
        """;

    private static readonly JsonSerializerOptions KeywordJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<RingCount>> ProbeAsync(SearchPlan plan, IReadOnlyList<int> radiiKm,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var parameters = ParametersOf(plan);
        parameters.AddDynamicParams(new
        {
            radiiKm = radiiKm.ToArray(),
            radiusMeters = radiiKm.Max() * 1000.0,
            minRelevance = options.Expansion.MinRelevance,
            minCount = options.Expansion.MinCount,
            minExact = options.Expansion.MinExact
        });
        var rings = await connection.QueryAsync<RingCount>(new CommandDefinition(ProbeSql, parameters,
            cancellationToken: ct));
        return rings.ToList();
    }

    public async Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(SearchPlan plan, int radiusKm,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var parameters = ParametersOf(plan);
        parameters.AddDynamicParams(new
        {
            radiusMeters = radiusKm * 1000.0,
            candidateLimit = options.RankCandidateLimit
        });
        var candidates = await connection.QueryAsync<SearchCandidate>(new CommandDefinition(CandidatesSql,
            parameters, cancellationToken: ct));
        return candidates.ToList();
    }

    private DynamicParameters ParametersOf(SearchPlan plan)
    {
        var match = options.Match;
        var filters = plan.Filters;
        return new DynamicParameters(new
        {
            originLat = plan.OriginLat,
            originLon = plan.OriginLon,
            now = plan.Now,
            keywords = JsonSerializer.Serialize(plan.Keywords, KeywordJson),
            keywordText = plan.KeywordText,
            categoryIds = plan.Categories.Select(category => category.Id).ToArray(),
            categoryConfidences = plan.Categories.Select(category => category.Confidence).ToArray(),
            isBrowse = plan.IsBrowse,
            filterCategoryIds = plan.FilterCategoryIds.ToArray(),
            includesOffers = plan.IncludesOffers,
            includesBranches = plan.IncludesBranches,
            priceTypes = filters.PriceTypes.ToArray(),
            minPrice = filters.MinPrice,
            maxPrice = filters.MaxPrice,
            minRating = (decimal?)filters.MinRating,
            verifiedOnly = filters.VerifiedOnly,
            inStockOnly = filters.InStockOnly,
            defaultStockSeconds = plan.DefaultStockWindow.TotalSeconds,
            // The windows are only read by the in-stock filter; other searches don't send them.
            stockCategoryIds = filters.InStockOnly ? plan.StockWindows.Keys.ToArray() : Array.Empty<Guid>(),
            stockWindowSeconds = filters.InStockOnly
                ? plan.StockWindows.Values.Select(window => window.TotalSeconds).ToArray()
                : Array.Empty<double>(),
            titleScore = match.Title,
            textScore = match.Text,
            similarScale = match.SimilarScale,
            categoryScale = match.CategoryScale,
            browseScore = match.Browse
        });
    }
}
