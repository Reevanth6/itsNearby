using System.Collections.Immutable;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.Modules.Trust.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Everything a score is made of (07 §4.5, 01 §3.6), each from 0 to 1. SRCH-04.1, D010: ranking reads these five
/// features and nothing else, so no plan, tier, entitlement, payment, sponsorship or credit can reach it.
/// </summary>
public sealed record RankingFeatures(double Match, double Geo, double Freshness, double Trust, double Quality)
{
    /// <summary>Score = Σ weight × feature: between 0 and 1, since the weights add up to 1.</summary>
    public double ScoreWith(SearchWeights weights) =>
        (weights.Match * Match) + (weights.Geo * Geo) + (weights.Freshness * Freshness) + (weights.Trust * Trust)
        + (weights.Quality * Quality);
}

/// <summary>
/// Search's reading of the one freshness rule (<see cref="OfferFreshness"/>, ST-060 design §7, B-6): a document's
/// timestamps are UTC <see cref="DateTime"/>s, and search shows only the public states (FRESH, AGING, STALE).
/// </summary>
public static class FreshnessLabels
{
    public static string Of(OfferFreshnessState state) => OfferFreshness.LabelOf(state);

    /// <summary>01 §5.4. Fields are independent: stale stock and a fresh price show each as it is (CAT-06).</summary>
    public static OfferFreshnessState StateOf(DateTime? confirmedAtUtc, TimeSpan window, DateTimeOffset at,
        bool isManaged) =>
        OfferFreshness.PublicStateOf(new FreshnessFact(
            confirmedAtUtc is { } confirmedAt ? new DateTimeOffset(confirmedAt, TimeSpan.Zero) : null, window,
            isManaged), at);
}

/// <summary>A ranked result: the document, its kind, its features and score, and its place in the order.</summary>
internal sealed record RankedResult(
    SearchCandidate Candidate, ResultKind Kind, RankingFeatures Features, double Score, ResultPosition Position);

/// <summary>What ranking needs besides the documents: radius used, moment, what was searched, order.</summary>
internal sealed record RankingContext(
    int RadiusKm, DateTimeOffset RankedAt, bool IsProductSearch, IReadOnlyList<ResultKind> ResultKinds,
    SearchSort Sort, QueryVocabulary Vocabulary)
{
    /// <summary>What is under a serious report (<see cref="ISeriousReports"/>), by branch or offer id.</summary>
    public IReadOnlySet<Guid> SeriouslyReported { get; init; } = ImmutableHashSet<Guid>.Empty;

    /// <summary>Shops are asked for (<see cref="SearchPlan.ListsShops"/>).</summary>
    public bool ListsShops { get; init; }

    /// <summary>A report on a shop counts for its items too; one on an item, for that item alone.</summary>
    public bool IsSeriouslyReported(SearchCandidate candidate) =>
        SeriouslyReported.Contains(candidate.Id) || SeriouslyReported.Contains(candidate.BranchId);
}

/// <summary>
/// Ranking (07 §4.5, 01 §3.3/§3.6, D002): each candidate gets its kind (the tier), its features and score, and a
/// deterministic position: tier, then the sort's value, score descending, distance, branch id, document id. When shops
/// are asked for, they are the first tier, the businesses that only come to you the second, and offers the third
/// (DEC-110).
/// </summary>
internal sealed class SearchRanker(SearchOptions options)
{
    /// <summary>Of a search that asks for shops: both come before every <see cref="ResultKind"/>'s own.</summary>
    private const int ShopTier = -2;
    private const int VisitingBusinessTier = -1;

    public IReadOnlyList<RankedResult> Rank(IReadOnlyList<SearchCandidate> candidates, RankingContext context)
    {
        // A branch with a matching offer on the list is not also shown as one that "may sell" it; and when shops are
        // asked for, a shop on the list is not shown again for each of its offers.
        var repeatedKind = context.ListsShops ? ResultKind.ExactOffer : ResultKind.PotentialSeller;
        var shownDocKind = context.ListsShops ? DocKinds.Branch : DocKinds.Offer;
        var shownBranches = candidates.Where(candidate => candidate.DocKind == shownDocKind)
            .Select(candidate => candidate.BranchId).ToHashSet();
        return candidates
            .Select(candidate => (Candidate: candidate,
                Kind: KindOf(candidate, context.IsProductSearch && !context.ListsShops)))
            .Where(entry => entry.Kind != repeatedKind || !shownBranches.Contains(entry.Candidate.BranchId))
            .Where(entry => context.ResultKinds.Count == 0 || context.ResultKinds.Contains(entry.Kind))
            .Select(entry => RankedResultOf(entry.Candidate, entry.Kind, context))
            .OrderBy(result => result.Position)
            .ToList();
    }

    /// <summary>
    /// 01 §3.3: an offer is an EXACT_OFFER. A branch is a POTENTIAL_SELLER when a product is searched and only its
    /// categories matched (it may sell it, unconfirmed); otherwise a PROVIDER (a service, or its name was searched).
    /// </summary>
    public static ResultKind KindOf(SearchCandidate candidate, bool isProductSearch) =>
        candidate.DocKind == DocKinds.Offer ? ResultKind.ExactOffer
        : isProductSearch && !candidate.MatchesTitle ? ResultKind.PotentialSeller
        : ResultKind.Provider;

    /// <summary>The strictest window among the document's categories, per field (01 §5.4).</summary>
    public static CategoryFreshness FreshnessWindowsOf(SearchCandidate candidate, QueryVocabulary vocabulary)
    {
        var windows = candidate.CategoryIds
            .Select(id => vocabulary.CategoriesById.TryGetValue(id, out var category)
                ? category.Freshness
                : vocabulary.Source.DefaultFreshness)
            .DefaultIfEmpty(vocabulary.Source.DefaultFreshness)
            .ToList();
        return new CategoryFreshness(windows.Min(window => window.PriceFreshFor),
            windows.Min(window => window.StockFreshFor), windows.Min(window => window.ServiceDetailsFreshFor));
    }

    /// <summary>True only when the stock is fresh and IN_STOCK or LOW_STOCK (03 §4.7 availabilityConfirmed).</summary>
    public static bool IsAvailabilityConfirmed(SearchCandidate candidate, OfferFreshnessState stockFreshness) =>
        stockFreshness == OfferFreshnessState.Fresh
        && SearchDocumentValues.AvailableStockStatuses.Contains(candidate.StockStatus);

    private RankedResult RankedResultOf(SearchCandidate candidate, ResultKind kind, RankingContext context)
    {
        var features = new RankingFeatures(
            Math.Clamp(candidate.MatchScore, 0, 1), GeoOf(candidate, context.RadiusKm),
            FreshnessOf(candidate, context), TrustOf(candidate, context), QualityOf(candidate));
        var score = features.ScoreWith(options.Weights);
        var position = new ResultPosition(TierOf(candidate, kind, context), SortValueOf(candidate, context.Sort), score,
            candidate.DistanceKm ?? 0, candidate.BranchId, candidate.Id);
        return new RankedResult(candidate, kind, features, score, position);
    }

    /// <summary>D002, but for a search that asks for shops (DEC-110).</summary>
    private static int TierOf(SearchCandidate candidate, ResultKind kind, RankingContext context)
    {
        if (!context.ListsShops || kind != ResultKind.Provider) return (int)kind;
        return candidate.HasPremisesNearby ? ShopTier : VisitingBusinessTier;
    }

    /// <summary>
    /// 07 §4.5 f_geo: a storefront within the radius 1 − distance/radius; a service area covering the origin 0.8 plus
    /// its coverage-specificity bonus (SQ-9). A HYBRID shop whose area also covers the origin takes the better of the
    /// two, so a shop near the edge of the radius that serves your area isn't scored as far away.
    /// </summary>
    private double GeoOf(SearchCandidate candidate, int radiusKm)
    {
        if (candidate.DistanceKm is not { } distanceKm) return CoverageGeoOf(candidate);
        var storefrontGeo = Math.Clamp(1 - (distanceKm / radiusKm), 0, 1);
        return candidate.CoversOrigin ? Math.Max(storefrontGeo, CoverageGeoOf(candidate)) : storefrontGeo;
    }

    private double CoverageGeoOf(SearchCandidate candidate) =>
        options.CoverageSpecificity.GeoOf(candidate.CoverageAreaKm2);

    /// <summary>
    /// f_fresh: the average over the facts the document confirms (price, stock, service details) of FRESH 1, AGING
    /// <see cref="SearchSignals.AgingFreshness"/>, STALE 0; an unmanaged listing 0; nothing to confirm
    /// <see cref="SearchSignals.UnconfirmedFreshness"/>.
    /// </summary>
    private double FreshnessOf(SearchCandidate candidate, RankingContext context)
    {
        var signals = options.Signals;
        var isManaged = candidate.ManagementStatus == SearchDocumentValues.Managed;
        if (!isManaged) return 0;
        var windows = FreshnessWindowsOf(candidate, context.Vocabulary);
        var states = new List<OfferFreshnessState>();
        if (candidate.PriceType is not null)
            states.Add(FreshnessLabels.StateOf(candidate.PriceConfirmedAt, windows.PriceFreshFor, context.RankedAt,
                isManaged));
        if (candidate.StockStatus is not null)
            states.Add(FreshnessLabels.StateOf(candidate.StockConfirmedAt, windows.StockFreshFor, context.RankedAt,
                isManaged));
        if (candidate.ServiceConfirmedAt is not null)
            states.Add(FreshnessLabels.StateOf(candidate.ServiceConfirmedAt, windows.ServiceDetailsFreshFor,
                context.RankedAt, isManaged));
        if (states.Count == 0) return signals.UnconfirmedFreshness;
        return states.Average(state => state switch
        {
            OfferFreshnessState.Fresh => 1,
            OfferFreshnessState.Aging => signals.AgingFreshness,
            _ => 0
        });
    }

    /// <summary>
    /// f_trust: verified, else managed, else an unmanaged listing. A serious report takes a verified one down to
    /// managed and no further (DEC-104 item 2): the listing stays, and nothing on its card changes.
    /// </summary>
    private double TrustOf(SearchCandidate candidate, RankingContext context)
    {
        var signals = options.Signals;
        if (candidate.IsVerifiedProvider && !context.IsSeriouslyReported(candidate)) return signals.VerifiedTrust;
        return candidate.IsVerifiedProvider || candidate.ManagementStatus == SearchDocumentValues.Managed
            ? signals.ManagedTrust
            : signals.UnmanagedTrust;
    }

    /// <summary>f_quality: the Bayesian platform rating out of 5, and the document's quality score.</summary>
    private double QualityOf(SearchCandidate candidate)
    {
        var signals = options.Signals;
        var reviewCount = Math.Max(candidate.ReviewCount, 0);
        var weightedCount = signals.RatingPriorCount + reviewCount;
        var bayesianRating = weightedCount == 0
            ? signals.RatingPriorMean
            : ((signals.RatingPriorCount * signals.RatingPriorMean)
               + (reviewCount * (double)(candidate.RatingAvg ?? 0))) / weightedCount;
        return (signals.RatingShare * Math.Clamp(bayesianRating / SearchSignals.MaxStars, 0, 1))
            + ((1 - signals.RatingShare) * Math.Clamp(candidate.QualityScore, 0, 1));
    }

    /// <summary>
    /// The sort's own value: none for relevance; the distance (a covering service area is 0 km); the price among
    /// FIXED and STARTING_AT, other prices and none last (01 §3.5).
    /// </summary>
    private static double SortValueOf(SearchCandidate candidate, SearchSort sort) => sort switch
    {
        SearchSort.Distance => candidate.DistanceKm ?? 0,
        SearchSort.PriceLow => SearchDocumentValues.ComparablePriceTypes.Contains(candidate.PriceType)
            && candidate.PriceAmount is { } price
            ? (double)price
            : double.MaxValue,
        _ => 0
    };
}
