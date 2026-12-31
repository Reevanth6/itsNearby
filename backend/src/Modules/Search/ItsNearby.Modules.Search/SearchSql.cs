using System.Globalization;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The SQL of a query with something to match, or a category to browse (07 §3–§4), and the fragments
/// <see cref="PlaceSearchSql"/> shares. Every value is a parameter (<see cref="PostgresSearchDocumentStore"/> sends
/// them); the text is put together from constant fragments.
/// </summary>
internal static class SearchSql
{
    internal const string Origin = "ST_SetSRID(ST_MakePoint(@originLon, @originLat), 4326)::geography";

    /// <summary>The origin on the plane, for service areas (<see cref="Reach"/>).</summary>
    internal const string OriginPoint = "ST_SetSRID(ST_MakePoint(@originLon, @originLat), 4326)";

    /// <summary>
    /// Each keyword's forms OR-ed, the keywords AND-ed (aggregates from migration 0019). Null when there are none.
    /// </summary>
    private const string Keywords = $"{AllOfStart}@keywords{AllOfEnd}";

    /// <summary>The same of the keywords that named no category (<see cref="SearchPlan.OtherKeywords"/>).</summary>
    private const string OtherKeywords = $"{AllOfStart}@otherKeywords{AllOfEnd}";

    /// <summary>Before the JSON parameter that holds the keywords.</summary>
    private const string AllOfStart = """
        (SELECT search.tsquery_all(keyword.forms)
         FROM (SELECT search.tsquery_any(phraseto_tsquery('public.itsnearby_simple', form.text)) AS forms
               FROM jsonb_array_elements(
        """;

    /// <summary>After it.</summary>
    private const string AllOfEnd = """
        ::jsonb) WITH ORDINALITY AS keyword(forms, position)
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
    /// Postgres doesn't see that the two <c>&lt;&gt;</c> conditions leave none. Don't write those with <c>=</c>: that
    /// is the predicate of a kind's point index, and the planner then ANDs the whole of it into reads by words or
    /// cells (the probe of a search of providers only went from 12 to 140 ms, DEC-024). Reads by place have their own
    /// (<c>PlaceSearchSql.OfSearchedKind</c>).
    /// </summary>
    internal const string PassesFilters = $"""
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
        -- ST-040 slice 2 (design §11): a document carries its branch's weekly pattern, override dates and live expiry,
        -- written from the Provider module's rule (OpeningHours). The open patterns are hashed once per query; only a
        -- document whose special hours touch yesterday or today reads its branch's open periods. No pattern or no row
        -- is closed. The pattern holds only inside the window the refresh computed (its override dates end there), so
        -- it is used only while every patterned branch's window covers the request: one index probe, run once per
        -- query. Once any window has run out (the refresh stopped), each branch is read from its own open periods,
        -- which end with its window, so the filter fails closed.
        AND (NOT @openNow OR CASE
          WHEN d.hours_override_dates && @overrideCheckDates::datemultirange
            OR NOT coalesce((SELECT min(window_end.periods_until) > @now::timestamptz
                             FROM search.branch_availability AS window_end
                             WHERE window_end.hours_pattern_id IS NOT NULL), false) THEN EXISTS (
            SELECT 1 FROM search.branch_availability AS availability
            WHERE availability.branch_id = d.branch_id AND availability.open_periods @> @now::timestamptz)
          ELSE d.hours_pattern_id IN (
            SELECT pattern.id FROM search.hours_patterns AS pattern
            WHERE pattern.weekly_open_minutes @> @minuteOfWeek::integer) END)
        AND (NOT @liveStatusAvailable OR d.live_available_until > @now)
        """;

    /// <summary>
    /// 03 §3.13: searchable and matching the query, its categories or its similar titles, or anything for a browse;
    /// then the category filter and the others (<see cref="PassesFilters"/>). The similar title comes last: Postgres
    /// checks a row's alternatives in this order, and a word similarity costs about 9 µs a row (DEC-025).
    /// </summary>
    internal const string Matches = $"""
        d.is_searchable
        AND (@isBrowse OR d.tsv @@ {Keywords} OR d.category_ids && @categoryIds::uuid[] OR {SimilarTitle})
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
    /// DEC-024: in a ring up to <see cref="SearchExpansion.CellBoundMaxKm"/>, only documents in its cells
    /// (<see cref="LocationCells.OfRing"/>); null for a wider ring, whose cells reach most of the city and would only
    /// add work to the index scan. A superset of the ring, so <see cref="WithinRadius"/> still decides.
    /// </summary>
    private const string InRingCells = "(@ringCells::text[] IS NULL OR d.location_cells && @ringCells::text[])";

    /// <summary>The match's text part: every keyword in the title, brand or model, else anywhere in the text.</summary>
    private const string TextScore = """
        CASE WHEN query.keywords IS NULL THEN 0
             WHEN ts_filter(d.tsv, '{a}') @@ query.keywords THEN @titleScore
             WHEN d.tsv @@ query.keywords THEN @textScore
             ELSE 0 END
        """;

    /// <summary>
    /// The match feature (<see cref="SearchMatchScores"/>), and the three facts of the text that a result's place
    /// depends on (<see cref="SearchCandidate.MatchesTitle"/> and the two after it). A similar title scores the word
    /// similarity of the keyword it resembles least (<c>&lt;%</c> is that similarity at the threshold), and nothing
    /// when a keyword is only inside a longer word (<see cref="InsideAWord"/>). On 5 lakh documents each similarity
    /// cost about 9 µs a row, so a row whose score it can't raise skips it (each score is at most its scale times 1):
    /// a text match, when any scores at least what a similar title, a category or a browse can (DEC-024), and a
    /// document in a category that scores at least what any similar title can (DEC-025).
    /// The <c>OFFSET 0</c> has the words worked out once: without it, Postgres copies their sub-query to each mention
    /// of them and plans every copy (12 a read of candidates, ST-060 design §23.18).
    /// </summary>
    private static readonly string Relevance = $$"""
        CROSS JOIN LATERAL (SELECT {{Keywords}} AS keywords, {{OtherKeywords}} AS other_keywords OFFSET 0) AS query
        CROSS JOIN LATERAL (SELECT
            CASE WHEN least(@titleScore, @textScore) >= greatest(@similarScale,
                        @categoryScale * @maxCategoryConfidence, CASE WHEN @isBrowse THEN @browseScore ELSE 0 END)
                      AND d.tsv @@ query.keywords
                 THEN CASE WHEN ts_filter(d.tsv, '{a}') @@ query.keywords THEN @titleScore ELSE @textScore END
                 ELSE greatest({{TextScore}},
                   CASE WHEN cardinality(@typedKeywords::text[]) = 0
                          OR d.category_ids && @outscoringCategoryIds::uuid[] THEN 0
                        ELSE coalesce((SELECT CASE WHEN least_similar.similarity
                                                         >= current_setting('pg_trgm.word_similarity_threshold')::float8
                                                   THEN least_similar.similarity END
                                       FROM (SELECT min(CASE WHEN {{InsideAWord("typed.keyword", "typed.word_start")}}
                                                             THEN 0
                                                             ELSE word_similarity(typed.keyword, d.trigram_text) END)
                                               AS similarity
                                             FROM unnest(@typedKeywords::text[], @typedWordStarts::text[])
                                               AS typed(keyword, word_start)) AS least_similar), 0) * @similarScale END,
                   coalesce((SELECT max(category.confidence)
                             FROM unnest(@categoryIds::uuid[], @categoryConfidences::float8[])
                               AS category(id, confidence)
                             WHERE category.id = ANY(d.category_ids)), 0) * @categoryScale,
                   CASE WHEN @isBrowse THEN @browseScore ELSE 0 END) END AS score,
            coalesce(ts_filter(d.tsv, '{a}') @@ query.keywords, false) AS matches_title,
            coalesce(d.tsv @@ query.keywords, false) AS matches_text,
            coalesce(ts_filter(d.tsv, '{a}') @@ query.other_keywords, false) AS matches_other_words) AS relevance
        """;

    /// <summary>
    /// 07 SR-2 steps 1–2 for a query with something to match, or a category to browse: the relevant matches
    /// (relevance at least <c>MinRelevance</c>) within the largest ring of <c>@radiiKm</c> are found once, from the
    /// text, trigram or category index, each with its reach (0 m when its service area covers the origin, else its
    /// storefront distance), and every ring is counted from that set, capped at <c>MinCount</c> and <c>MinExact</c>.
    /// <see cref="CandidateFinder"/> asks for the rings wider than cells together, and for a ring within them only when
    /// its candidates were cut. When shops are asked for, no offer counts, and the second count is of the shops within
    /// the ring (DEC-110, <see cref="RingCount"/>). Counting with a <c>LIMIT</c>ed scan (as
    /// <see cref="PlaceSearchSql.PlaceProbeSql"/> does) made the planner expect enough rows quickly from the location
    /// index and test the match on every document in the ring: on 40,000 documents over a second for "plumber"
    /// (measured with JIT off, ADR-16). Don't add a <c>LIMIT</c> to <c>matched</c>. Its work grows with the relevant
    /// matches in the ring's cells; a wider ring's with those in the city: when that makes search p95 pass 400 ms,
    /// start the OpenSearch shadow (ADR-05).
    /// </summary>
    internal static readonly string MatchProbeSql = $"""
        WITH matched AS MATERIALIZED (
          SELECT d.doc_kind, reach.storefront_meters,
            CASE WHEN reach.covers_origin THEN 0 ELSE reach.storefront_meters END AS reach_meters
          FROM search.search_documents d {Relevance} {Reach}
          WHERE {Matches} AND {InRingCells} AND {WithinRadius} AND relevance.score >= @minRelevance
            AND (NOT @listsShops OR d.doc_kind <> '{DocKinds.Offer}'))
        SELECT ring.km AS radiusKm,
          (SELECT least(count(*), @minCount) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0)::int AS firstPartyCount,
          (SELECT least(count(*), @minExact) FROM matched
           WHERE matched.reach_meters <= ring.km * 1000.0
             AND CASE WHEN @listsShops
                 THEN matched.doc_kind = '{DocKinds.Branch}' AND matched.storefront_meters <= ring.km * 1000.0
                 ELSE matched.doc_kind = '{DocKinds.Offer}' END)::int AS exactCount
        FROM unnest(@radiiKm::int[]) AS ring(km)
        ORDER BY ring.km
        """;

    /// <summary>What ranking and the card read of a candidate (<see cref="SearchCandidate"/>).</summary>
    internal const string CandidateColumns = """
        d.id, d.doc_kind AS docKind, d.branch_id AS branchId, d.business_id AS businessId,
          d.catalog_item_id AS catalogItemId, d.category_ids AS categoryIds, d.location_type AS locationType,
          d.coverage_area_km2::float8 AS coverageAreaKm2, d.title, d.title_kn AS titleKn, d.brand, d.model,
          d.price_type AS priceType, d.price_amount AS priceAmount, d.price_confirmed_at AS priceConfirmedAt,
          d.stock_status AS stockStatus, d.stock_confirmed_at AS stockConfirmedAt,
          d.service_confirmed_at AS serviceConfirmedAt, d.is_verified_provider AS isVerifiedProvider,
          d.rating_avg AS ratingAvg, d.review_count AS reviewCount, d.management_status AS managementStatus,
          d.quality_score::float8 AS qualityScore
        """;

    /// <summary>Whether the document is in a category the words name.</summary>
    private const string InNamedCategory = "d.category_ids && @categoryIds::uuid[]";

    private const string NamesNoCategory = "cardinality(@categoryIds::uuid[]) = 0";

    /// <summary>
    /// <see cref="ResultPlaces.PlaceOf"/> in SQL, for the cut; a test compares the two over the same documents. Only
    /// the parts a row needs are worked out, and those that depend on the search alone fold away when it is planned.
    /// </summary>
    private static readonly string Place = $"""
        CASE WHEN d.doc_kind = '{DocKinds.Offer}' THEN CASE
               WHEN NOT @hasWords OR @comparesPrices OR relevance.matches_title THEN {NumberOf(ResultPlace.NamedOffer)}
               WHEN {NamesNoCategory} AND relevance.matches_text THEN {NumberOf(ResultPlace.RelatedOffer)}
               WHEN {NamesNoCategory} OR NOT {InNamedCategory} THEN {NumberOf(ResultPlace.LooselyRelated)}
               WHEN relevance.matches_other_words THEN {NumberOf(ResultPlace.NamedOffer)}
               ELSE {NumberOf(ResultPlace.RelatedOffer)} END
             WHEN @listsShops AND storefront.distance_km IS NOT NULL THEN {NumberOf(ResultPlace.Shop)}
             WHEN @listsShops THEN {NumberOf(ResultPlace.VisitingBusiness)}
             WHEN @hasPotentialSellers AND NOT relevance.matches_title THEN {NumberOf(ResultPlace.MaySell)}
             WHEN {NamesNoCategory} OR {InNamedCategory}
               OR (relevance.matches_title AND relevance.matches_other_words) THEN {NumberOf(ResultPlace.Business)}
             ELSE {NumberOf(ResultPlace.LooselyRelated)} END
        """;

    private static string NumberOf(ResultPlace place) => ((int)place).ToString(CultureInfo.InvariantCulture);

    internal static readonly string CandidatesSql = $"""
        SELECT {Place} AS place,
          {CandidateColumns}, storefront.distance_km AS distanceKm, reach.covers_origin AS coversOrigin,
          relevance.score AS matchScore, relevance.matches_title AS matchesTitle, relevance.matches_text AS matchesText,
          relevance.matches_other_words AS matchesOtherWords
        FROM search.search_documents d {Relevance} {Reach}
        CROSS JOIN LATERAL (SELECT CASE WHEN reach.storefront_meters <= @radiusMeters
            THEN reach.storefront_meters / 1000 END AS distance_km) AS storefront
        WHERE {Matches} AND {InRingCells} AND {WithinRadius}
        -- For the relevance sort the cut orders as ranking does (07 SR-2 step 3): by place (DEC-117), so that it never
        -- drops a better one for a worse one; then the match; then distance, a service area covering the origin
        -- counting as 0 km. The DISTANCE and PRICE_LOW sorts use the same cut (ST-034 makes it follow the sort's key).
        ORDER BY place, relevance.score DESC, coalesce(storefront.distance_km, 0), d.id
        LIMIT @candidateLimit
        """;

    /// <summary>
    /// Where <see cref="ExactModelSql"/> matches a key: written out for each search by <see cref="WithModelPrefixes"/>.
    /// </summary>
    private const string ModelPrefixes = "<model prefixes>";

    /// <summary>
    /// 07 SR-4, ST-060 design §23.14 item 5 (B-8): the offers of the query's brand and model within the radius,
    /// nearest first (a service area covering the origin as 0 m), from <c>ix_sd_identity_prefix</c> (0062): each key
    /// is a constant <c>LIKE</c> prefix when the statement is planned, so a range of the index. Only offers carry an
    /// identity key, so there is no kind condition (an <c>=</c> on <c>doc_kind</c> would bring in
    /// <c>gx_sd_offer_point</c>, DEC-024). The visitor's category filter applies, never the categories the query
    /// names. Read once a search at its widest radius; each ring takes its rows in memory (<see cref="ExactModels"/>).
    /// </summary>
    internal const string ExactModelSql = $"""
        SELECT {CandidateColumns}, reach.storefront_meters AS storefrontMeters, reach.covers_origin AS coversOrigin,
          CASE WHEN reach.covers_origin THEN 0 ELSE reach.storefront_meters END AS reach_meters
        FROM search.search_documents d {Reach}
        WHERE d.is_searchable AND d.identity_key IS NOT NULL AND {ModelPrefixes}
          AND (cardinality(@filterCategoryIds::uuid[]) = 0 OR d.category_ids && @filterCategoryIds::uuid[])
          AND {PassesFilters} AND {WithinRadius}
        ORDER BY reach_meters, d.id
        LIMIT @maxModelCandidates
        """;

    /// <summary>
    /// BUG-084: the words that an offer within the search's reach has in its title, brand or model: one further away
    /// could not be listed, and another city's are no part of this search (ADR-14). Not a description's, which say much
    /// that isn't for sale ("free delivery"), nor a shop's name. The whole <c>tsv</c> is matched too, as only that has
    /// an index. At most <see cref="OffersLookedAtPerWord"/> offers of a word are looked at: one in half of the
    /// descriptions and in no title took 176 ms on 40,000 documents without that bound.
    /// Which ones is Postgres's choice, so a word in thousands of descriptions and a few titles may be missed: accepted,
    /// as the answer is then empty, as before. Weight A is the title, brand and model (<see cref="SearchDocumentWriter"/>).
    /// </summary>
    internal const string OfferedWordsSql = $$"""
        SELECT asked.word
        FROM unnest(@words::text[]) AS asked(word)
        CROSS JOIN LATERAL (SELECT plainto_tsquery('public.itsnearby_simple', asked.word) AS lexeme) AS query
        WHERE EXISTS (
          SELECT 1 FROM (
            SELECT d.tsv FROM search.search_documents AS d {{Reach}}
            WHERE d.is_searchable AND d.tsv @@ query.lexeme
              AND d.doc_kind = '{{DocKinds.Offer}}' AND (d.valid_until IS NULL OR d.valid_until > @now)
              AND {{InRingCells}} AND {{WithinRadius}}
            LIMIT {{OffersLookedAtPerWord}}) AS offer
          WHERE ts_filter(offer.tsv, '{a}') @@ query.lexeme)
        """;

    /// <summary>A word for sale is in the title of one of so many offers that have it anywhere.</summary>
    private const string OffersLookedAtPerWord = "1000";

    /// <summary>The parameter of each model key's condition, followed by its position.</summary>
    internal const string ModelPrefixParameter = "modelPrefix";

    /// <summary>
    /// The SQL with <see cref="ModelPrefixes"/> written out, one <c>LIKE</c> a key OR-ed (a BitmapOr of index ranges):
    /// <c>LIKE ANY(@array)</c> can't use the index. Npgsql prepares nothing (no <c>Max Auto Prepare</c>), so each
    /// statement is planned with its values; a generic plan would lose the ranges, and a test fails if it is set.
    /// </summary>
    internal static string WithModelPrefixes(string sql, SearchPlan plan) =>
        sql.Replace(ModelPrefixes, "(" + string.Join(" OR ", plan.ModelPrefixes.Select((_, position) =>
            $@"d.identity_key LIKE @{ModelPrefixParameter}{position} ESCAPE '\'")) + ")", StringComparison.Ordinal);

    /// <summary>The parameter of each typed keyword's similarity condition, followed by its position.</summary>
    internal const string TypedKeywordParameter = "typedKeyword";

    /// <summary>
    /// The SQL with <see cref="SimilarTitle"/> written out: a title resembling every typed keyword, one indexable
    /// condition each, so the trigram index finds only those titles (07 SD-5). Resembling the whole query let
    /// "ac repair" match every "... repair" title (word similarity 0.7): 2,777 of 40,000 documents to score, and a
    /// probe over its 200 ms budget. A keyword only inside a longer word doesn't count (<see cref="InsideAWord"/>).
    /// </summary>
    internal static string WithSimilarTitle(string sql, SearchPlan plan) =>
        sql.Replace(SimilarTitle, plan.TypedKeywords.Count == 0
            ? "false"
            : "(" + string.Join(" AND ", plan.TypedKeywords.Select((_, position) =>
                $"@{TypedKeywordParameter}{position} <% d.trigram_text AND NOT "
                    + InsideAWord($"@{TypedKeywordParameter}{position}", $"@{WordStartParameter}{position}"))) + ")",
                StringComparison.Ordinal);

    /// <summary>The parameter of each typed keyword's <see cref="WordStart"/>, followed by its position.</summary>
    internal const string WordStartParameter = "typedWordStart";

    /// <summary>
    /// BUG-085: the title has the keyword as it was typed, but at the start of no word, so it is a part of another
    /// word and no misspelling: "cement" resembles "replacement" by 0.71, over the 0.6 a typo needs, and three such
    /// offers nearby ended the search before the ring with the cement in it.
    /// </summary>
    private static string InsideAWord(string keyword, string wordStart) =>
        $"(strpos(d.trigram_text, {keyword}) > 0 AND d.trigram_text !~ {wordStart})";

    /// <summary>
    /// The pattern of a word that starts with this keyword. A keyword with a digit may be a part of a model number
    /// ("1200" of "hs1200"), which is worth finding: its pattern is empty and matches every title. The others are
    /// letters and marks only (<see cref="QueryText.Normalize"/>), so nothing in them needs escaping.
    /// </summary>
    internal static string WordStart(string typedKeyword) =>
        typedKeyword.All(QueryText.IsWordCharacter) && !typedKeyword.Any(char.IsDigit) ? @"\m" + typedKeyword : "";

    /// <summary>
    /// The <c>@overrideCheckDates</c> of the open-now filter: yesterday and today in Asia/Kolkata, as a
    /// <c>datemultirange</c> literal. Open now reads both days' hours (yesterday's overnight hours may still be open),
    /// so special hours on either send the document to its branch's open periods (design §11).
    /// </summary>
    internal static string OverrideCheckDates(DateTimeOffset now)
    {
        var today = IndiaWeek.LocalDate(now);
        return string.Create(CultureInfo.InvariantCulture,
            $"{{[{today.AddDays(-1):yyyy-MM-dd},{today.AddDays(1):yyyy-MM-dd})}}");
    }
}
