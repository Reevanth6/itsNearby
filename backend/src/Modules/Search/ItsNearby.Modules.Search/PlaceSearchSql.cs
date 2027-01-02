using static ItsNearby.Modules.Search.SearchSql;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The SQL of a query of only a place (<see cref="SearchPlan.IsPlaceBrowse"/>, DEC-024): everything in reach matches,
/// so it reads nearest first from the point indexes instead of from the words.
/// </summary>
internal static class PlaceSearchSql
{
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

    /// <summary>The origin's cell among offers' service areas (<see cref="LocationCells.Covering"/>).</summary>
    private const string OfferCoveringCell = "@offerCoveringCell::text";

    /// <summary>The origin's cell among branches' service areas.</summary>
    private const string BranchCoveringCell = "@branchCoveringCell::text";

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

    /// <summary>
    /// 07 SR-2 steps 1–2 for a query of only a place (<see cref="SearchPlan.IsPlaceBrowse"/>): every document in reach
    /// matches unless a filter narrows it, and reading them all took 2.2 s on 5 lakh documents (DEC-023). So
    /// <c>near</c> looks through the <c>@nearestLookLimit</c> nearest documents with a storefront (each offer of a shop
    /// is one; only the kinds searched for), stopping at the <c>MinCount</c>th the filters pass, and reads up to
    /// <c>MinCount</c> service areas covering the origin from its cells. Every such document nearer than the last one
    /// it looked at is known, so when <c>near</c> is enough, it holds what makes the first ring that is enough so, and
    /// everything in the rings before it. Only when it isn't (the filters pass few of the documents it looked through)
    /// does <c>reached</c> add every one they pass in the largest ring, unordered, so the planner reads a filter's
    /// index (migrations 0025 and 0026; in stock has none); that is slow when they pass many elsewhere in the city
    /// (DEC-024 item 6). Without the look's limit a nearest-first read for a filter that passes almost none could walk
    /// the city whatever indexes there are: the planner expects to reach <c>MinCount</c> early (up to 9 s, DEC-024).
    /// </summary>
    internal const string PlaceProbeSql = $"""
        WITH near AS MATERIALIZED (
          (SELECT d.id, d.doc_kind, d.reach_meters
           FROM (SELECT d.id, d.doc_kind, d.branch_id, d.valid_until, d.category_ids, d.price_type, d.price_amount,
                   d.rating_avg, d.is_verified_provider, d.management_status, d.stock_status, d.stock_confirmed_at,
                   d.hours_pattern_id, d.hours_override_dates, d.live_available_until,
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

    /// <summary>
    /// The order of the cut: offers first, then distance with a covering service area as 0 km, then id.
    /// </summary>
    private const string CutOrder = $"""
        found.doc_kind = '{DocKinds.Offer}' DESC, coalesce(found.storefront_meters, 0), found.id
        """;

    private const string FoundColumns = "found.id, found.doc_kind, found.storefront_meters, found.covers_origin";

    /// <summary>
    /// The candidates of a query of only a place, cut as <see cref="SearchSql.CandidatesSql"/> cuts them (every
    /// document scores <c>@browseScore</c>, so by <see cref="CutOrder"/>), from four reads in that order: offers whose
    /// service area covers the origin and whose storefront (if any) is out of the radius, offers with a storefront in
    /// the radius, then the same of branches. Once the cut is full the reads that are left don't run; a read for a
    /// kind the filters leave out is folded away. The cut is made before the cards' columns are read (BUG-089, design
    /// Docs/design/BUG-089-place-reads.md).
    /// <para>
    /// The two storefront reads state their limit differently, and the lists are the same either way. The planner knows
    /// <c>@candidateLimit</c> but not the room that is left, for which it takes the read that gives its first rows
    /// soonest. Offers with a rare filter need the known one: else it walks outward past 13,000 of them to find 6 (13
    /// to 189 ms). Branches, whose number in reach it puts far too low, need the other: else it reads and sorts all
    /// 10,000 (56 to 255 ms; design §2.3).
    /// </para>
    /// </summary>
    internal static readonly string PlaceCandidatesSql = $"""
        WITH covering_offers AS MATERIALIZED (
          {CoveringPart(PlaceOffers, "@candidateLimit")}),
        offers AS MATERIALIZED (
          SELECT {FoundColumns} FROM covering_offers AS found
          UNION ALL
          {NearestPart(PlaceOffers, "@candidateLimit", RoomAfter("covering_offers"))}),
        covering_branches AS MATERIALIZED (
          {CoveringPart(PlaceBranches, RoomAfter("offers"))}),
        cut AS MATERIALIZED (
          SELECT {FoundColumns}
          FROM (
            SELECT {FoundColumns} FROM offers AS found
            UNION ALL
            SELECT {FoundColumns} FROM covering_branches AS found
            UNION ALL
            {NearestPart(PlaceBranches, BranchRoom, BranchRoom)}) AS found
          ORDER BY {CutOrder}
          LIMIT @candidateLimit)
        SELECT {CandidateColumns}, found.storefront_meters / 1000 AS distanceKm, found.covers_origin AS coversOrigin,
          @browseScore AS matchScore, false AS matchesTitle
        FROM cut AS found
        JOIN search.search_documents d ON d.id = found.id
        -- Again: a join doesn't keep the cut's order.
        ORDER BY {CutOrder}
        """;

    /// <summary>A property: the statement above is built before a field here would be.</summary>
    private static string BranchRoom => RoomAfter("offers", "covering_branches");

    /// <summary>
    /// How much of the cut the <paramref name="earlierReads"/> leave; they may hold more than it (ties).
    /// </summary>
    private static string RoomAfter(params string[] earlierReads) =>
        "(SELECT greatest(@candidateLimit"
        + string.Concat(earlierReads.Select(read => $" - (SELECT count(*) FROM {read})")) + ", 0))";

    /// <summary>
    /// The offers or branches whose service area covers the origin and whose storefront, if any, is out of the
    /// radius: all at 0 km for the cut, so by id, at most <paramref name="limit"/>. The covering cell is the kind's
    /// own, so the kind's condition isn't repeated (<see cref="SearchSql.PassesFilters"/> says why it shouldn't be).
    /// The documents whose area's box holds the origin are put in order first, and their areas checked in that order
    /// until there are enough, not all 33,895 of a cell with full catalogs (BUG-090). Keep the numbered array: a
    /// sub-query with the order, or a common table expression, gives the same rows but has Postgres 16 walk an index by
    /// id, or check every area and sort again (design BUG-089 §2.1). <c>ctid</c> is where the row is stored: it can't
    /// change within the one statement, and finding a row by it costs less than by its id.
    /// </summary>
    private static string CoveringPart(PlaceKind kind, string limit) => $"""
        (SELECT covering.id, covering.doc_kind, NULL::float8 AS storefront_meters, true AS covers_origin
           FROM unnest((SELECT array_agg(d.ctid ORDER BY d.id) FROM search.search_documents d
                        WHERE {kind.IncludesParameter} AND {Matches}
                          AND d.location_cells && ARRAY[{kind.CoveringCell}]
                          AND d.coverage::geometry ~ {OriginPoint}))
             WITH ORDINALITY AS in_cell(row_place, position)
           CROSS JOIN LATERAL (
             SELECT d.id, d.doc_kind FROM search.search_documents d
             WHERE d.ctid = in_cell.row_place AND {AreaCoversOrigin}
               AND NOT coalesce(ST_Distance(d.public_point, {Origin}, false) <= @radiusMeters, false)
             OFFSET 0) AS covering
           ORDER BY in_cell.position LIMIT {limit})
        """;

    /// <summary>
    /// The offers or branches with a storefront in the radius, nearest first, at most <paramref name="limit"/> and
    /// those as far as the last one; the read ends at the radius (<see cref="InReachBox"/>). Ordered by distance
    /// alone: with a second key the planner can't read the point index nearest first. So the ties come too (the offers
    /// of one branch share its point), and the cut takes the lowest ids of them, the same on every page. Nothing is
    /// read when there is no <paramref name="room"/>.
    /// </summary>
    private static string NearestPart(PlaceKind kind, string limit, string room) => $"""
        (SELECT nearest.id, nearest.doc_kind, nearest.storefront_meters, nearest.covers_origin
           FROM (SELECT d.id, d.doc_kind, ST_Distance(d.public_point, {Origin}, false) AS storefront_meters,
                   coalesce(ST_Covers(d.coverage::geometry, {OriginPoint}), false) AS covers_origin
                 FROM search.search_documents d
                 WHERE {kind.IncludesParameter} AND {Matches} AND {kind.Condition} AND {InReachBox}
                 ORDER BY d.public_point <-> {Origin} FETCH FIRST {limit} ROWS WITH TIES) AS nearest
           WHERE {room} > 0 AND nearest.storefront_meters <= @radiusMeters)
        """;

    /// <summary>
    /// One kind's reads for a query of only a place: the filter switch that includes it, its condition and the
    /// origin's cell among its service areas.
    /// </summary>
    private sealed record PlaceKind(string IncludesParameter, string Condition, string CoveringCell);
}
