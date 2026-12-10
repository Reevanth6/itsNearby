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
/// with its parameters' values: a condition such as <c>@isBrowse OR …</c> folds away. The SQL (<see cref="SearchSql"/>,
/// <see cref="PlaceSearchSql"/>) is put together from constant fragments, with one similarity condition per typed
/// keyword (<see cref="SearchSql.WithSimilarTitle"/>); every value is a parameter.
/// </summary>
internal sealed class PostgresSearchDocumentStore(IDbConnectionFactory database, SearchOptions options)
    : ISearchDocumentStore
{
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
        var candidatesSql = plan.IsPlaceBrowse ? PlaceSearchSql.PlaceCandidatesSql : SearchSql.CandidatesSql;
        var candidates = await connection.QueryAsync<SearchCandidate>(new CommandDefinition(
            SearchSql.WithSimilarTitle(candidatesSql, plan), parameters, cancellationToken: ct));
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
        var probeSql = plan.IsPlaceBrowse ? PlaceSearchSql.PlaceProbeSql : SearchSql.MatchProbeSql;
        var rings = await connection.QueryAsync<RingCount>(new CommandDefinition(
            SearchSql.WithSimilarTitle(probeSql, plan), parameters, cancellationToken: ct));
        return rings.ToList();
    }

    /// <summary>The radius whose cells bound the read (DEC-024), or null for a ring too wide for cells.</summary>
    private double? CellRadiusMetersOf(int radiusKm) =>
        radiusKm <= options.Expansion.CellBoundMaxKm ? radiusKm * 1000.0 : null;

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
            // Being in one of these scores at least what any similar title can (SearchSql.Relevance).
            outscoringCategoryIds = plan.Categories
                .Where(category => category.Confidence * match.CategoryScale >= match.SimilarScale)
                .Select(category => category.Id).ToArray(),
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
            parameters.Add(SearchSql.TypedKeywordParameter + position, plan.TypedKeywords[position]);
        }

        return parameters;
    }
}
