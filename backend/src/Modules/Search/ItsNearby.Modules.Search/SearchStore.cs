using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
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

    /// <summary>
    /// 07 SR-4: the <c>LIKE</c> patterns of the exact-model path, each a <c>brand|model|</c> key with <c>\</c>,
    /// <c>%</c> and <c>_</c> escaped and <c>%</c> after it (B-8); empty when the query names no brand and model.
    /// </summary>
    public IReadOnlyList<string> ModelPrefixes { get; init; } = [];

    /// <summary>
    /// The keywords that named none of <see cref="Categories"/>, when there are some: "havells" of "havells fan".
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> OtherKeywords { get; init; } = [];

    /// <summary>The query asks for shops, and for no brand's or model's (<see cref="SearchPlanner"/>).</summary>
    public bool AsksForShop { get; init; }

    /// <summary>A product is searched (<see cref="SearchPlanner.IsProductSearch"/>).</summary>
    public bool IsProductSearch { get; init; }

    /// <summary>The lowest price comes first (01 §3.5).</summary>
    public bool ComparesPrices { get; init; }

    /// <summary>
    /// A business that matches only by its category may sell what is searched (01 §3.3); when shops are asked for, it
    /// is what was asked for.
    /// </summary>
    public bool HasPotentialSellers => IsProductSearch && !ListsShops;

    /// <summary>
    /// Shops are listed, and before what they sell (DEC-110; design Docs/design/BUG-007-second-look.md §2): they are
    /// asked for, and may be shown. "Angadi in Whitefield" is a query of only a place: it lists what is there.
    /// </summary>
    public bool ListsShops => AsksForShop && !IsPlaceBrowse && IncludesBranches
        && (Filters.ResultKinds.Count == 0 || Filters.ResultKinds.Contains(ResultKind.Provider));

    /// <summary>The exact-model path runs: the query names a model, and offers may be shown.</summary>
    public bool HasModelSearch => ModelPrefixes.Count > 0 && IncludesOffers;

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
/// One ring of the ladder (07 SR-2): its radius and its counts of relevant first-party matches and exact offers. A
/// ring is enough when either count reaches its minimum (<see cref="SearchExpansion.IsEnough"/>); its other count may
/// then be less than the ring holds. When shops are asked for (DEC-110), offers count in neither, and the shops within
/// the ring take the place of the exact offers: a few of them are as good an answer.
/// </summary>
internal sealed record RingCount(int RadiusKm, int FirstPartyCount, int ExactCount)
{
    /// <summary>The counts among the candidates read: the ring's own unless they were cut.</summary>
    public static RingCount Of(SearchRing ring, double minRelevance, bool listsShops)
    {
        var relevant = ring.Candidates.Where(candidate => candidate.MatchScore >= minRelevance).ToList();
        var offerCount = relevant.Count(candidate => candidate.DocKind == DocKinds.Offer);
        if (!listsShops) return new RingCount(ring.RadiusKm, relevant.Count, offerCount);
        var shopCount = relevant.Count(candidate =>
            candidate.DocKind == DocKinds.Branch && candidate.HasPremisesNearby);
        return new RingCount(ring.RadiusKm, relevant.Count - offerCount, shopCount);
    }
}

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

    /// <summary>There is a place to go to within the radius. Without one, the business only comes to you.</summary>
    public bool HasPremisesNearby => DistanceKm is not null;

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

    /// <summary>
    /// Every keyword is somewhere in the text: the title, brand or model, the categories' names or the description.
    /// </summary>
    public bool MatchesText { get; init; }

    /// <summary>
    /// The title, brand or model has every one of <see cref="SearchPlan.OtherKeywords"/>; false when there are none.
    /// </summary>
    public bool MatchesOtherWords { get; init; }

    /// <summary>
    /// The exact-model path's read only (<see cref="SearchSql.ExactModelSql"/>): how far the storefront is, at any
    /// distance; null without one. Each ring works out <see cref="DistanceKm"/> from it (<see cref="ExactModels"/>).
    /// </summary>
    public double? StorefrontMeters { get; init; }
}

/// <summary>The search documents (07 SD-1); a fake in unit tests.</summary>
internal interface ISearchDocumentStore
{
    /// <summary>A reader for one search, on a connection of its own until it is disposed.</summary>
    Task<ISearchDocumentReader> OpenAsync(SearchPlan plan, CancellationToken ct);
}

/// <summary>One search's reads (07 SR-2), one after another.</summary>
internal interface ISearchDocumentReader : IAsyncDisposable
{
    /// <summary>
    /// The same search's reader for other words (DEC-110), over this one's connection: disposing this one ends both.
    /// </summary>
    ISearchDocumentReader For(SearchPlan otherPlan);

    /// <summary>The best <see cref="SearchOptions.RankCandidateLimit"/> matches within the radius, by match.</summary>
    Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(int radiusKm, CancellationToken ct);

    /// <summary>
    /// 07 SR-4: at most <see cref="SearchOptions.ModelCandidateLimit"/> offers of the plan's model keys within the
    /// radius, nearest first (<see cref="SearchSql.ExactModelSql"/>).
    /// </summary>
    Task<IReadOnlyList<SearchCandidate>> FindExactModelsAsync(int radiusKm, CancellationToken ct);

    /// <summary>
    /// The probe: the counts of these rings, smallest first, capped at <c>MinCount</c> and <c>MinExact</c>.
    /// </summary>
    Task<IReadOnlyList<RingCount>> CountRingsAsync(IReadOnlyList<int> radiiKm, CancellationToken ct);

    /// <summary>
    /// Which of the words an offer within the radius is named with (BUG-084, <see cref="SearchSql.OfferedWordsSql"/>).
    /// </summary>
    Task<IReadOnlySet<string>> FindOfferedWordsAsync(IReadOnlyList<string> words, int radiusKm, CancellationToken ct);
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
    public async Task<ISearchDocumentReader> OpenAsync(SearchPlan plan, CancellationToken ct) =>
        new PostgresSearchDocumentReader(await database.OpenAsync(ct), plan, options);
}

/// <summary>One search's reads of <see cref="PostgresSearchDocumentStore"/>.</summary>
internal sealed class PostgresSearchDocumentReader(
    NpgsqlConnection connection, SearchPlan plan, SearchOptions options) : ISearchDocumentReader
{
    private static readonly JsonSerializerOptions KeywordJson = new(JsonSerializerDefaults.Web);

    public ValueTask DisposeAsync() => connection.DisposeAsync();

    public ISearchDocumentReader For(SearchPlan otherPlan) =>
        new PostgresSearchDocumentReader(connection, otherPlan, options);

    public async Task<IReadOnlyList<SearchCandidate>> FindCandidatesAsync(int radiusKm, CancellationToken ct) =>
        (await connection.QueryAsync<SearchCandidate>(CandidatesCommand(radiusKm, ct))).ToList();

    /// <summary>The read of candidates as it is sent, so a test can see the place each was cut by (DEC-117).</summary>
    internal CommandDefinition CandidatesCommand(int radiusKm, CancellationToken ct)
    {
        var parameters = ParametersOfPlan();
        parameters.AddDynamicParams(new
        {
            radiusMeters = radiusKm * 1000.0,
            ringCells = RingCellsOf(radiusKm),
            candidateLimit = options.RankCandidateLimit
        });
        var candidatesSql = plan.IsPlaceBrowse ? PlaceSearchSql.PlaceCandidatesSql : SearchSql.CandidatesSql;
        return new CommandDefinition(SearchSql.WithSimilarTitle(candidatesSql, plan), parameters,
            cancellationToken: ct);
    }

    public async Task<IReadOnlyList<SearchCandidate>> FindExactModelsAsync(int radiusKm, CancellationToken ct) =>
        (await connection.QueryAsync<SearchCandidate>(ExactModelsCommand(radiusKm, ct))).ToList();

    /// <summary>The exact-model read as it is sent, so a test can see its plan (ST-060 design §23.14 item 9).</summary>
    internal CommandDefinition ExactModelsCommand(int radiusKm, CancellationToken ct)
    {
        var parameters = ParametersOfPlan();
        parameters.AddDynamicParams(new
        {
            radiusMeters = radiusKm * 1000.0,
            maxModelCandidates = options.ModelCandidateLimit
        });
        for (var position = 0; position < plan.ModelPrefixes.Count; position++)
        {
            parameters.Add(SearchSql.ModelPrefixParameter + position, plan.ModelPrefixes[position]);
        }
        return new CommandDefinition(SearchSql.WithModelPrefixes(SearchSql.ExactModelSql, plan), parameters,
            cancellationToken: ct);
    }

    /// <summary>
    /// Read through the largest ring's cells when it has them (<see cref="RingCellsOf"/>), else city-wide.
    /// </summary>
    public async Task<IReadOnlyList<RingCount>> CountRingsAsync(IReadOnlyList<int> radiiKm, CancellationToken ct)
    {
        var parameters = ParametersOfPlan();
        parameters.AddDynamicParams(new
        {
            radiiKm = radiiKm.ToArray(),
            radiusMeters = radiiKm.Max() * 1000.0,
            ringCells = RingCellsOf(radiiKm.Max()),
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

    public async Task<IReadOnlySet<string>> FindOfferedWordsAsync(IReadOnlyList<string> words, int radiusKm,
        CancellationToken ct) =>
        (await connection.QueryAsync<string>(new CommandDefinition(SearchSql.OfferedWordsSql, new
        {
            words = words.ToArray(), now = plan.Now, originLat = plan.OriginLat, originLon = plan.OriginLon,
            radiusMeters = radiusKm * 1000.0, ringCells = RingCellsOf(radiusKm)
        }, cancellationToken: ct)))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>The cells that bound the read (DEC-024), or null for a ring too wide for cells.</summary>
    private string[]? RingCellsOf(int radiusKm) => radiusKm <= options.Expansion.CellBoundMaxKm
        ? LocationCells.OfRing(plan.OriginLat, plan.OriginLon, radiusKm * 1000.0)
        : null;

    private DynamicParameters ParametersOfPlan()
    {
        var match = options.Match;
        var filters = plan.Filters;
        var places = ResultPlaces.Of(plan);
        var parameters = new DynamicParameters(new
        {
            originLat = plan.OriginLat,
            originLon = plan.OriginLon,
            offerCoveringCell = LocationCells.Covering(plan.OriginLat, plan.OriginLon, DocKinds.Offer),
            branchCoveringCell = LocationCells.Covering(plan.OriginLat, plan.OriginLon, DocKinds.Branch),
            now = plan.Now,
            keywords = JsonSerializer.Serialize(plan.Keywords, KeywordJson),
            otherKeywords = JsonSerializer.Serialize(plan.OtherKeywords, KeywordJson),
            typedKeywords = plan.TypedKeywords.ToArray(),
            typedWordStarts = plan.TypedKeywords.Select(SearchSql.WordStart).ToArray(),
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
            listsShops = plan.ListsShops,
            hasWords = places.HasWords,
            hasPotentialSellers = places.HasPotentialSellers,
            comparesPrices = places.ComparesPrices,
            includesBranches = plan.IncludesBranches,
            priceTypes = filters.PriceTypes.ToArray(),
            minPrice = filters.MinPrice,
            maxPrice = filters.MaxPrice,
            minRating = (decimal?)filters.MinRating,
            verifiedOnly = filters.VerifiedOnly,
            inStockOnly = filters.InStockOnly,
            openNow = filters.OpenNow,
            liveStatusAvailable = filters.LiveStatusAvailable,
            minuteOfWeek = IndiaWeek.MinuteOfWeek(plan.Now),
            overrideCheckDates = SearchSql.OverrideCheckDates(plan.Now),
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
            parameters.Add(SearchSql.WordStartParameter + position, SearchSql.WordStart(plan.TypedKeywords[position]));
        }

        return parameters;
    }
}
