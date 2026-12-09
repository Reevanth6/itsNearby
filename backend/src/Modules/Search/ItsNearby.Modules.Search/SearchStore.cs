using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search.Contracts;
using Npgsql;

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

    /// <summary>
    /// The keywords as typed: a title resembling every one of them matches (trigram word similarity, typos, 07 SD-5).
    /// </summary>
    public required IReadOnlyList<string> TypedKeywords { get; init; }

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

    /// <summary>A browse without a category (a query of only a place): only the filters narrow the documents.</summary>
    public bool IsPlaceBrowse => IsBrowse && FilterCategoryIds.Count == 0;

    public bool IncludesOffers =>
        Filters.ResultKinds.Count == 0 || Filters.ResultKinds.Contains(ResultKind.ExactOffer);

    /// <summary>
    /// The result kinds include providers or potential sellers, and no filter is one only an offer passes: a price
    /// type or range, or in stock (a price and stock are an offer's, 01 §3.5). DEC-024: on 5 lakh documents reading
    /// the branches such a filter rejects took 4 s for a query of only a place.
    /// </summary>
    public bool IncludesBranches => !HasOfferOnlyFilter && (Filters.ResultKinds.Count == 0
        || Filters.ResultKinds.Any(kind => kind is ResultKind.Provider or ResultKind.PotentialSeller));

    private bool HasOfferOnlyFilter => Filters.PriceTypes.Count > 0 || Filters.MinPrice is not null
        || Filters.MaxPrice is not null || Filters.InStockOnly;
}

/// <summary>
/// One ring of the probe (07 SR-2): its radius and its counts of relevant first-party matches and exact offers,
/// capped at <c>MinCount</c> and <c>MinExact</c>. A ring is enough when either count reaches its minimum
/// (<see cref="SearchExpansion.IsEnough"/>); its other count may then be less than the ring holds.
/// </summary>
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
    /// <summary>
    /// The rings of <paramref name="radiiKm"/>, smallest first, up to the first that is enough
    /// (<see cref="SearchExpansion.IsEnough"/>), or all of them when none is: a store may stop counting there.
    /// </summary>
    Task<IReadOnlyList<RingCount>> ProbeAsync(SearchPlan plan, IReadOnlyList<int> radiiKm, CancellationToken ct);

    /// <summary>The best <see cref="SearchOptions.RankCandidateLimit"/> matches within the radius, by match.</summary>
    Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(SearchPlan plan, int radiusKm, CancellationToken ct);
}

/// <summary>
/// The Postgres search (ADR-05) over <c>search.search_documents</c> (07 §3–§4). A ring up to
/// <see cref="SearchExpansion.CellBoundMaxKm"/> is read through its location cells (DEC-024, migration 0025): the
/// text, trigram and category GIN indexes include each document's cells, so one index scan finds the matches near the
/// origin (07 SR-3). Every match and cell condition is an indexable predicate on the document's own columns, and the
/// query's tsquery is an uncorrelated scalar subquery (an init plan, so the GIN index can use it). A query of only a
/// place reads nearest first from the point index instead. Npgsql doesn't prepare these statements, so each is planned
/// with its parameters' values: a condition such as <c>@isBrowse OR …</c> folds away. The SQL is put together from
/// constant fragments, with one similarity condition per typed keyword (<see cref="WithSimilarTitle"/>); every value
/// is a parameter.
/// </summary>
internal sealed class PostgresSearchDocumentStore(IDbConnectionFactory database, SearchOptions options)
    : ISearchDocumentStore
{
    private const string Origin = "ST_SetSRID(ST_MakePoint(@originLon, @originLat), 4326)::geography";

    /// <summary>The origin on the plane, for service areas (<see cref="Reach"/>).</summary>
    private const string OriginPoint = "ST_SetSRID(ST_MakePoint(@originLon, @originLat), 4326)";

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
    /// Where <see cref="Matches"/> has a title resembling every typed keyword: written out for each search by
    /// <see cref="WithSimilarTitle"/>. Left in, it is a syntax error, not a silent "no typo matches".
    /// </summary>
    private const string SimilarTitle = "<similar title>";

    /// <summary>
    /// Not expired (checked again at query time for index lag, SRCH-X1), of a kind searched for, and passing the
    /// filters (01 §3.5). When the filters leave no kind, the first condition folds to false and nothing is read:
    /// Postgres doesn't see that the two <c>&lt;&gt;</c> conditions leave none. Don't write those with <c>=</c>: that is
    /// the predicate of a kind's point index, and the planner then ANDs the whole of it into reads by words or cells
    /// (the probe of a search of providers only went from 12 to 140 ms, DEC-024). <see cref="OfSearchedKind"/> is for
    /// reads by place.
    /// </summary>
    private const string PassesFilters = $"""
        (@includesOffers OR @includesBranches) AND (d.valid_until IS NULL OR d.valid_until > @now)
        AND (@includesOffers OR d.doc_kind <> '{DocKinds.Offer}')
        AND (@includesBranches OR d.doc_kind <> '{DocKinds.Branch}')
        AND (cardinality(@priceTypes::text[]) = 0 OR d.price_type = ANY(@priceTypes::text[]))
        AND ((@minPrice::numeric IS NULL AND @maxPrice::numeric IS NULL)
             OR (d.price_type IN ('{SearchDocumentValues.FixedPrice}', '{SearchDocumentValues.StartingAtPrice}')
                 AND d.price_amount >= coalesce(@minPrice::numeric, 0)
                 AND d.price_amount <= coalesce(@maxPrice::numeric, d.price_amount)))
        AND (@minRating::numeric IS NULL OR d.rating_avg >= @minRating::numeric)
        AND (NOT @verifiedOnly OR d.is_verified_provider)
        -- Only an offer is in stock: this filter leaves branches out (SearchPlan.IncludesBranches).
        AND (NOT @inStockOnly OR (d.management_status = '{SearchDocumentValues.Managed}'
             AND d.stock_status IN ('{SearchDocumentValues.InStock}', '{SearchDocumentValues.LowStock}')
             AND d.stock_confirmed_at >= @now - make_interval(secs => coalesce((
               SELECT min(coalesce(stock_window.seconds, @defaultStockSeconds))
               FROM unnest(d.category_ids) AS document_category(id)
               LEFT JOIN unnest(@stockCategoryIds::uuid[], @stockWindowSeconds::float8[])
                 AS stock_window(id, seconds) ON stock_window.id = document_category.id), @defaultStockSeconds))))
        """;

    /// <summary>
    /// 03 §3.13: searchable and matching the query, its similar titles or its categories, or anything for a browse;
    /// then the category filter and the others (<see cref="PassesFilters"/>).
    /// </summary>
    private const string Matches = $"""
        d.is_searchable
        AND (@isBrowse OR d.tsv @@ {Keywords} OR {SimilarTitle} OR d.category_ids && @categoryIds::uuid[])
        AND (cardinality(@filterCategoryIds::uuid[]) = 0 OR d.category_ids && @filterCategoryIds::uuid[])
        AND {PassesFilters}
        """;

    /// <summary>
    /// 07 SD-2/SD-3: how far the storefront is from the origin (spherical, SQ-2; null without one) and whether the
    /// service area covers the origin. DEC-024: on 5 lakh documents a spherical <c>ST_DWithin</c> filter cost about
    /// 16 µs a row and a geography <c>ST_Covers</c> 31 µs, where <c>ST_Distance</c> costs 2 µs and a planar
    /// <c>ST_Covers</c> 1 µs; the location cells do the narrowing their indexes did. A planar service area differs
    /// from the spherical one by metres along its edges, over generalised polygons.
    /// </summary>
    private const string Reach = $"""
        CROSS JOIN LATERAL (SELECT ST_Distance(d.public_point, {Origin}, false) AS storefront_meters,
            coalesce(ST_Covers(d.coverage::geometry, {OriginPoint}), false) AS covers_origin) AS reach
        """;

    /// <summary>A storefront within the radius, or a service area covering the origin (07 SD-2/SD-3).</summary>
    private const string WithinRadius = "(reach.storefront_meters <= @radiusMeters OR reach.covers_origin)";

    /// <summary>
    /// DEC-024: in a ring up to <see cref="SearchExpansion.CellBoundMaxKm"/>, only documents in its cells (null
    /// <c>@cellRadiusMeters</c> for a wider ring, whose cells reach most of the city and would only add work to the
    /// index scan). A superset of the ring, so <see cref="WithinRadius"/> still decides.
    /// </summary>
    private const string InRingCells = $"""
        (@cellRadiusMeters::float8 IS NULL
         OR d.location_cells && search.ring_cells({Origin}, @cellRadiusMeters::float8))
        """;

    /// <summary>
    /// A storefront in the box around the radius (<c>@radiusMeters</c>; migration 0026). Beside a nearest-first order
    /// it is an index condition the point index ends the read at, where <c>ST_DWithin</c> makes the planner read the
    /// whole radius and sort, so the radius itself is checked after the read.
    /// </summary>
    private const string InReachBox = $"d.public_point && search.reach_box({Origin}, @radiusMeters)";

    /// <summary>
    /// For a read by place: only the kind searched for when the filters leave the other out, written as the predicate
    /// of that kind's point index (<c>gx_sd_offer_point</c>, <c>gx_sd_branch_point</c>, migration 0026). From the index
    /// of both, a read for one kind walks past all of the other nearby (a shop's offers share its point).
    /// </summary>
    private const string OfSearchedKind = $"""
        (@includesOffers OR d.doc_kind = '{DocKinds.Branch}') AND (@includesBranches OR d.doc_kind = '{DocKinds.Offer}')
        """;

    /// <summary>The origin's cell among offers' service areas (migration 0025 keeps them per kind).</summary>
    private const string OfferCoveringCell = $"search.covering_cell({Origin}, '{DocKinds.Offer}')";

    /// <summary>The origin's cell among branches' service areas.</summary>
    private const string BranchCoveringCell = $"search.covering_cell({Origin}, '{DocKinds.Branch}')";

    /// <summary>The origin's cells among the service areas of the kinds searched for.</summary>
    private const string SearchedCoveringCells = $"""
        array_remove(ARRAY[CASE WHEN @includesOffers THEN {OfferCoveringCell} END,
               CASE WHEN @includesBranches THEN {BranchCoveringCell} END], NULL)
        """;

    /// <summary>
    /// The service area covers the origin; beside the origin's cell, which an index finds the areas reaching it by.
    /// </summary>
    private const string AreaCoversOrigin = $"ST_Covers(d.coverage::geometry, {OriginPoint})";

    /// <summary>How a read for a query of only a place picks offers (<see cref="PlaceKind"/>).</summary>
    private static readonly PlaceKind PlaceOffers = new("@includesOffers", $"d.doc_kind = '{DocKinds.Offer}'",
        OfferCoveringCell);

    private static readonly PlaceKind PlaceBranches = new("@includesBranches", $"d.doc_kind = '{DocKinds.Branch}'",
        BranchCoveringCell);

    /// <summary>The match's text part: every keyword in the title, brand or model, else anywhere in the text.</summary>
    private const string TextScore = """
        CASE WHEN query.keywords IS NULL THEN 0
             WHEN ts_filter(d.tsv, '{a}') @@ query.keywords THEN @titleScore
             WHEN d.tsv @@ query.keywords THEN @textScore
             ELSE 0 END
        """;

    /// <summary>
    /// The match feature (<see cref="SearchMatchScores"/>) and whether every keyword is in the title text. A similar
    /// title scores the word similarity of the keyword it resembles least, once each keyword (Postgres computes the
    /// two equal <c>min</c>s as one aggregate; <c>&lt;%</c> is that similarity at the threshold). DEC-024: when any
    /// text match scores at least what a similar title, a category or a browse can (each score is at most its scale
    /// times 1), a text match skips them; on 5 lakh documents each similarity cost about 9 µs a row.
    /// </summary>
    private const string Relevance = $$"""
        CROSS JOIN LATERAL (SELECT {{Keywords}} AS keywords) AS query
        CROSS JOIN LATERAL (SELECT
            CASE WHEN least(@titleScore, @textScore) >= greatest(@similarScale,
                        @categoryScale * @maxCategoryConfidence, CASE WHEN @isBrowse THEN @browseScore ELSE 0 END)
                      AND d.tsv @@ query.keywords
                 THEN CASE WHEN ts_filter(d.tsv, '{a}') @@ query.keywords THEN @titleScore ELSE @textScore END
                 ELSE greatest({{TextScore}},
                   CASE WHEN cardinality(@typedKeywords::text[]) = 0 THEN 0
                        ELSE coalesce((SELECT CASE WHEN min(word_similarity(typed.keyword, d.trigram_text))
                                                         >= current_setting('pg_trgm.word_similarity_threshold')::float8
                                                   THEN min(word_similarity(typed.keyword, d.trigram_text)) END
                                       FROM unnest(@typedKeywords::text[]) AS typed(keyword)), 0) * @similarScale END,
                   coalesce((SELECT max(category.confidence)
                             FROM unnest(@categoryIds::uuid[], @categoryConfidences::float8[])
                               AS category(id, confidence)
                             WHERE category.id = ANY(d.category_ids)), 0) * @categoryScale,
                   CASE WHEN @isBrowse THEN @browseScore ELSE 0 END) END AS score,
            coalesce(ts_filter(d.tsv, '{a}') @@ query.keywords, false) AS matches_title) AS relevance
        """;

    /// <summary>
    /// 07 SR-2 steps 1–2 for a query with something to match, or a category to browse: the relevant matches
    /// (relevance at least <c>MinRelevance</c>) within the largest ring of <c>@radiiKm</c> are found once, from the
    /// text, trigram or category index, each with its reach (0 m when its service area covers the origin, else its
    /// storefront distance), and every ring is counted from that set, capped at <c>MinCount</c> and <c>MinExact</c>.
    /// <see cref="ProbeAsync"/> sends one ring at a time while rings are cell bound, then the wider rings together.
    /// Counting with a <c>LIMIT</c>ed scan (as <see cref="PlaceProbeSql"/> does) made the planner expect enough rows
    /// quickly from the location index and test the match on every document in the ring: on 40,000 documents over a
    /// second for "plumber" (measured with JIT off, ADR-16). Don't add a <c>LIMIT</c> to <c>matched</c>. Its work grows
    /// with the relevant matches in the ring's cells; a wider ring's with those in the city: when that makes search
    /// p95 pass 400 ms, start the OpenSearch shadow (ADR-05).
    /// </summary>
    private const string MatchProbeSql = $"""
        WITH matched AS MATERIALIZED (
          SELECT d.doc_kind, CASE WHEN reach.covers_origin THEN 0 ELSE reach.storefront_meters END AS reach_meters
          FROM search.search_documents d {Relevance} {Reach}
          WHERE {Matches} AND {InRingCells} AND {WithinRadius} AND relevance.score >= @minRelevance)
        SELECT ring.km AS radiusKm,
          (SELECT least(count(*), @minCount) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0)::int AS firstPartyCount,
          (SELECT least(count(*), @minExact) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0 AND matched.doc_kind = '{DocKinds.Offer}')::int AS exactCount
        FROM unnest(@radiiKm::int[]) AS ring(km)
        ORDER BY ring.km
        """;

    /// <summary>
    /// 07 SR-2 steps 1–2 for a query of only a place (<see cref="SearchPlan.IsPlaceBrowse"/>): every document in reach
    /// matches unless a filter narrows it, and reading them all took 2.2 s on 5 lakh documents (DEC-023). So
    /// <c>near</c> looks through the <c>@nearestLookLimit</c> nearest documents with a storefront (each offer of a shop
    /// is one; only the kinds searched for), stopping at the <c>MinCount</c>th the filters pass, and reads up to
    /// <c>MinCount</c> service areas covering the origin from its cells. Every such document nearer than the last one
    /// it looked at is known, so when <c>near</c> is enough, it holds what makes the first ring that is enough so, and
    /// everything in the rings before it. Only when it isn't (the filters pass few documents) does <c>reached</c> add
    /// every one they pass in the largest ring, unordered, so the planner reads a filter's index (<c>ix_sd_price</c>,
    /// migration 0026). Without the look's limit a nearest-first read for such a filter could walk the city whatever
    /// indexes there are: the planner expects to reach <c>MinCount</c> early (up to 9 s, DEC-024).
    /// </summary>
    private const string PlaceProbeSql = $"""
        WITH near AS MATERIALIZED (
          (SELECT d.id, d.doc_kind, d.reach_meters
           FROM (SELECT d.id, d.doc_kind, d.valid_until, d.category_ids, d.price_type, d.price_amount, d.rating_avg,
                   d.is_verified_provider, d.management_status, d.stock_status, d.stock_confirmed_at,
                   d.public_point <-> {Origin} AS reach_meters
                 FROM search.search_documents d
                 WHERE d.is_searchable AND {OfSearchedKind} AND {InReachBox}
                 ORDER BY d.public_point <-> {Origin} LIMIT @nearestLookLimit) AS d
           WHERE {PassesFilters}
           ORDER BY d.reach_meters LIMIT @minCount)
          UNION ALL
          (SELECT d.id, d.doc_kind, 0 FROM search.search_documents d
           WHERE {Matches} AND d.location_cells && {SearchedCoveringCells}
             AND {AreaCoversOrigin} LIMIT @minCount)),
        reached AS MATERIALIZED (
          SELECT min(found.reach_meters) AS reach_meters, found.doc_kind
          FROM (
            SELECT near.id, near.doc_kind, near.reach_meters FROM near
            UNION ALL
            SELECT d.id, d.doc_kind, d.public_point <-> {Origin} FROM search.search_documents d
            WHERE (SELECT count(DISTINCT near.id) < @minCount
                     AND count(DISTINCT near.id) FILTER (WHERE near.doc_kind = '{DocKinds.Offer}') < @minExact
                   FROM near)
              AND {Matches} AND {OfSearchedKind} AND {InReachBox}) AS found
          -- A place browse scores every document @browseScore (Relevance).
          WHERE @browseScore >= @minRelevance
          GROUP BY found.id, found.doc_kind)
        SELECT ring.km AS radiusKm,
          (SELECT least(count(*), @minCount) FROM reached
           WHERE reached.reach_meters <= ring.km * 1000.0)::int AS firstPartyCount,
          (SELECT least(count(*), @minExact) FROM reached
           WHERE reached.reach_meters <= ring.km * 1000.0 AND reached.doc_kind = '{DocKinds.Offer}')::int AS exactCount
        FROM unnest(@radiiKm::int[]) AS ring(km)
        ORDER BY ring.km
        """;

    /// <summary>What ranking and the card read of a candidate (<see cref="SearchCandidate"/>).</summary>
    private const string CandidateColumns = """
        d.id, d.doc_kind AS docKind, d.branch_id AS branchId, d.business_id AS businessId,
          d.catalog_item_id AS catalogItemId, d.category_ids AS categoryIds, d.location_type AS locationType,
          d.coverage_area_km2::float8 AS coverageAreaKm2, d.title, d.title_kn AS titleKn, d.brand, d.model,
          d.price_type AS priceType, d.price_amount AS priceAmount, d.price_confirmed_at AS priceConfirmedAt,
          d.stock_status AS stockStatus, d.stock_confirmed_at AS stockConfirmedAt,
          d.service_confirmed_at AS serviceConfirmedAt, d.is_verified_provider AS isVerifiedProvider,
          d.rating_avg AS ratingAvg, d.review_count AS reviewCount, d.management_status AS managementStatus,
          d.quality_score::float8 AS qualityScore
        """;

    private const string CandidatesSql = $"""
        SELECT {CandidateColumns}, storefront.distance_km AS distanceKm, reach.covers_origin AS coversOrigin,
          relevance.score AS matchScore, relevance.matches_title AS matchesTitle
        FROM search.search_documents d {Relevance} {Reach}
        CROSS JOIN LATERAL (SELECT CASE WHEN reach.storefront_meters <= @radiusMeters
            THEN reach.storefront_meters / 1000 END AS distance_km) AS storefront
        WHERE {Matches} AND {InRingCells} AND {WithinRadius}
        -- For the relevance sort the cut orders as ranking does (07 SR-2 step 3): offers first, the tier they can
        -- reach; then the match; then distance, a service area covering the origin counting as 0 km. The DISTANCE
        -- and PRICE_LOW sorts use the same cut (ST-034 makes it follow the sort's key).
        ORDER BY d.doc_kind = '{DocKinds.Offer}' DESC, relevance.score DESC, coalesce(storefront.distance_km, 0), d.id
        LIMIT @candidateLimit
        """;

    /// <summary>
    /// The candidates of a query of only a place, cut as <see cref="CandidatesSql"/> cuts them (every document scores
    /// <c>@browseScore</c>, so: offers first, then distance with a covering service area as 0 km, then id), from reads
    /// that each hold their kind's part of the cut: offers and branches whose service area covers the origin and whose
    /// storefront (if any) is out of the radius, by id; offers and branches with a storefront in the radius, nearest
    /// first (<see cref="InReachBox"/> says why the radius comes after). Branches only fill what offers leave of the
    /// cut, so where offers fill it their reads stop at once (a <c>LIMIT</c> of 0); a read for a kind the filters leave
    /// out is folded away.
    /// </summary>
    private static readonly string PlaceCandidatesSql = $"""
        WITH offers AS MATERIALIZED (
          {CoveringPart(PlaceOffers, "@candidateLimit")}
          UNION ALL
          {NearestPart(PlaceOffers, "@candidateLimit")}),
        branches AS (
          {CoveringPart(PlaceBranches, BranchesLeft)}
          UNION ALL
          {NearestPart(PlaceBranches, BranchesLeft)}),
        found AS (
          SELECT offers.id, offers.doc_kind, offers.storefront_meters, offers.covers_origin FROM offers
          UNION ALL
          SELECT branches.id, branches.doc_kind, branches.storefront_meters, branches.covers_origin FROM branches)
        SELECT {CandidateColumns}, found.storefront_meters / 1000 AS distanceKm, found.covers_origin AS coversOrigin,
          @browseScore AS matchScore, false AS matchesTitle
        FROM found
        JOIN search.search_documents d ON d.id = found.id
        ORDER BY found.doc_kind = '{DocKinds.Offer}' DESC, coalesce(found.storefront_meters, 0), found.id
        LIMIT @candidateLimit
        """;

    /// <summary>How much of the cut the offers leave for branches.</summary>
    private const string BranchesLeft = "(SELECT greatest(@candidateLimit - count(*), 0) FROM offers)";

    /// <summary>The parameter of each typed keyword's similarity condition, followed by its position.</summary>
    private const string TypedKeywordParameter = "typedKeyword";

    private static readonly JsonSerializerOptions KeywordJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<RingCount>> ProbeAsync(SearchPlan plan, IReadOnlyList<int> radiiKm,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        if (plan.IsPlaceBrowse) return await CountRingsAsync(connection, plan, radiiKm, ct);

        // DEC-024: a ring that is enough saves counting the wider ones, which read more of the city.
        var expansion = options.Expansion;
        var rings = new List<RingCount>();
        foreach (var radiusKm in radiiKm.Where(radiusKm => radiusKm <= expansion.CellBoundMaxKm))
        {
            var ring = (await CountRingsAsync(connection, plan, [radiusKm], ct))[0];
            rings.Add(ring);
            if (expansion.IsEnough(ring)) return rings;
        }

        var widerRadiiKm = radiiKm.Where(radiusKm => radiusKm > expansion.CellBoundMaxKm).ToList();
        if (widerRadiiKm.Count > 0) rings.AddRange(await CountRingsAsync(connection, plan, widerRadiiKm, ct));
        return rings;
    }

    public async Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(SearchPlan plan, int radiusKm,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var parameters = ParametersOf(plan);
        parameters.AddDynamicParams(new
        {
            radiusMeters = radiusKm * 1000.0,
            cellRadiusMeters = CellRadiusMetersOf(radiusKm),
            candidateLimit = options.RankCandidateLimit
        });
        var candidates = await connection.QueryAsync<SearchCandidate>(new CommandDefinition(
            WithSimilarTitle(plan.IsPlaceBrowse ? PlaceCandidatesSql : CandidatesSql, plan), parameters,
            cancellationToken: ct));
        return candidates.ToList();
    }

    /// <summary>
    /// The counts of these rings: through the largest one's cells when it has them (<see cref="CellRadiusMetersOf"/>),
    /// else city-wide.
    /// </summary>
    private async Task<IReadOnlyList<RingCount>> CountRingsAsync(NpgsqlConnection connection, SearchPlan plan,
        IReadOnlyList<int> radiiKm, CancellationToken ct)
    {
        var parameters = ParametersOf(plan);
        parameters.AddDynamicParams(new
        {
            radiiKm = radiiKm.ToArray(),
            radiusMeters = radiiKm.Max() * 1000.0,
            cellRadiusMeters = CellRadiusMetersOf(radiiKm.Max()),
            minRelevance = options.Expansion.MinRelevance,
            minCount = options.Expansion.MinCount,
            minExact = options.Expansion.MinExact,
            nearestLookLimit = options.Expansion.NearestLookLimit
        });
        var probeSql = WithSimilarTitle(plan.IsPlaceBrowse ? PlaceProbeSql : MatchProbeSql, plan);
        var rings = await connection.QueryAsync<RingCount>(new CommandDefinition(probeSql, parameters,
            cancellationToken: ct));
        return rings.ToList();
    }

    /// <summary>The radius whose cells bound the read (DEC-024), or null for a ring too wide for cells.</summary>
    private double? CellRadiusMetersOf(int radiusKm) =>
        radiusKm <= options.Expansion.CellBoundMaxKm ? radiusKm * 1000.0 : null;

    /// <summary>
    /// The offers or branches whose service area covers the origin and whose storefront, if any, is out of the
    /// radius: all at 0 km for the cut, so by id, at most <paramref name="limit"/>. The covering cell is the kind's own,
    /// so the kind's condition isn't repeated (<see cref="PassesFilters"/> says why it shouldn't be).
    /// </summary>
    private static string CoveringPart(PlaceKind kind, string limit) => $"""
        (SELECT d.id, d.doc_kind, NULL::float8 AS storefront_meters, true AS covers_origin
           FROM search.search_documents d
           WHERE {kind.IncludesParameter} AND {Matches} AND d.location_cells && ARRAY[{kind.CoveringCell}]
             AND {AreaCoversOrigin}
             AND NOT coalesce(ST_Distance(d.public_point, {Origin}, false) <= @radiusMeters, false)
           ORDER BY d.id LIMIT {limit})
        """;

    /// <summary>
    /// The offers or branches with a storefront in the radius, nearest first, at most <paramref name="limit"/>; the
    /// read ends at the radius (<see cref="InReachBox"/>). Ordered by distance alone: with a second key the planner
    /// can't read the point index nearest first, so storefronts at exactly the last one's distance (offers of one
    /// branch share its point) are cut in the index's order, the same each time while the documents don't change.
    /// </summary>
    private static string NearestPart(PlaceKind kind, string limit) => $"""
        (SELECT nearest.id, nearest.doc_kind, nearest.storefront_meters, nearest.covers_origin
           FROM (SELECT d.id, d.doc_kind, ST_Distance(d.public_point, {Origin}, false) AS storefront_meters,
                   coalesce(ST_Covers(d.coverage::geometry, {OriginPoint}), false) AS covers_origin
                 FROM search.search_documents d
                 WHERE {kind.IncludesParameter} AND {Matches} AND {kind.Condition} AND {InReachBox}
                 ORDER BY d.public_point <-> {Origin} LIMIT {limit}) AS nearest
           WHERE nearest.storefront_meters <= @radiusMeters)
        """;

    /// <summary>
    /// The SQL with <see cref="SimilarTitle"/> written out: a title resembling every typed keyword, one indexable
    /// condition each, so the trigram index finds only those titles (07 SD-5). Resembling the whole query let
    /// "ac repair" match every "... repair" title (word similarity 0.7): 2,777 of 40,000 documents to score, and a
    /// probe over its 200 ms budget.
    /// </summary>
    private static string WithSimilarTitle(string sql, SearchPlan plan) =>
        sql.Replace(SimilarTitle, plan.TypedKeywords.Count == 0
            ? "false"
            : "(" + string.Join(" AND ", plan.TypedKeywords.Select((_, position) =>
                $"@{TypedKeywordParameter}{position} <% d.trigram_text")) + ")", StringComparison.Ordinal);

    private DynamicParameters ParametersOf(SearchPlan plan)
    {
        var match = options.Match;
        var filters = plan.Filters;
        var parameters = new DynamicParameters(new
        {
            originLat = plan.OriginLat,
            originLon = plan.OriginLon,
            now = plan.Now,
            keywords = JsonSerializer.Serialize(plan.Keywords, KeywordJson),
            typedKeywords = plan.TypedKeywords.ToArray(),
            categoryIds = plan.Categories.Select(category => category.Id).ToArray(),
            categoryConfidences = plan.Categories.Select(category => category.Confidence).ToArray(),
            maxCategoryConfidence = plan.Categories.Select(category => category.Confidence).DefaultIfEmpty(0).Max(),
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
        for (var position = 0; position < plan.TypedKeywords.Count; position++)
        {
            parameters.Add(TypedKeywordParameter + position, plan.TypedKeywords[position]);
        }

        return parameters;
    }

    /// <summary>
    /// One kind's reads for a query of only a place: the filter switch that includes it, its condition and the
    /// origin's cell among its service areas.
    /// </summary>
    private sealed record PlaceKind(string IncludesParameter, string Condition, string CoveringCell);
}
