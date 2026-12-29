using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Search;

/// <summary>
/// One page's answer, before it becomes the response: the results shown, each with its branch's details.
/// </summary>
internal sealed record SearchAnswer(
    SearchQuery Query, QueryInterpretation? Interpretation, SearchScope Scope, IReadOnlyList<RankedResult> Results,
    IReadOnlyDictionary<Guid, BranchCard> Branches, string? NextCursor, bool MayViewContacts = false)
{
    /// <summary>The page's offers' price details by offer id (ST-060 design §13.6); none when not read.</summary>
    public IReadOnlyDictionary<Guid, OfferPriceDetails> OfferPrices { get; init; } =
        new Dictionary<Guid, OfferPriceDetails>();

    /// <summary>The page's rentals by offer id (ST-112); none when it has none.</summary>
    public IReadOnlyDictionary<Guid, RentalCard> Rentals { get; init; } = new Dictionary<Guid, RentalCard>();
}

/// <summary>
/// The response (03 §4.7) from a page's answer: the query summary (SRCH-03.3), where results were looked for
/// (LOC-03.1), the cards, the third-party status and the notices (01 §3.3).
/// </summary>
internal sealed class SearchResults(SearchOptions options, IFeatureFlags flags)
{
    public const string RadiusExpandedNotice = "RADIUS_EXPANDED";
    public const string OutsideCoverageNotice = "OUTSIDE_COVERAGE";
    public const string ThirdPartyUnavailableNotice = "THIRD_PARTY_UNAVAILABLE";
    private const int OriginDecimals = 3;

    public SearchResult ResultOf(SearchAnswer answer, QueryVocabulary vocabulary, DateTimeOffset rankedAt)
    {
        var lang = answer.Query.Lang;
        var location = LocationOf(answer.Scope);
        // OD-04: third-party potential sellers need a licensed adapter, which doesn't exist yet. With the flag on the
        // status says so; with it off, they are simply not part of search.
        var isThirdPartyOn = flags.IsEnabled(Flags.ThirdPartyPlaces);
        var notices = new List<string>();
        if (location.AutoExpanded) notices.Add(RadiusExpandedNotice);
        if (!new GeoPoint(answer.Scope.Origin.Lat, answer.Scope.Origin.Lon).IsInBengaluruBox)
            notices.Add(OutsideCoverageNotice); // LOC-01.6: search still runs
        if (isThirdPartyOn) notices.Add(ThirdPartyUnavailableNotice);
        var cardContext = new CardContext(lang, vocabulary, rankedAt, answer.OfferPrices)
        {
            Rentals = answer.Rentals
        };
        return new SearchResult(
            SummaryOf(answer, vocabulary),
            location,
            answer.Results.Select(result => SearchCards.WithBranch(SearchCards.CardOf(result, cardContext),
                result.Kind, answer.Branches[result.Candidate.BranchId], answer.MayViewContacts)).ToList(),
            answer.NextCursor,
            new SearchMeta(isThirdPartyOn ? "UNAVAILABLE" : "DISABLED", []),
            notices);
    }

    /// <summary>
    /// LOC-03.1: the radius used; with the automatic ladder past its first ring, the ring it started from. The origin
    /// is rounded to 3 decimal places (about 110 m), as logs round it (LOC-01.4).
    /// </summary>
    private SearchLocation LocationOf(SearchScope scope)
    {
        var firstRingKm = options.Expansion.Ladder[0];
        var isExpanded = !scope.IsManual && scope.RadiusKm > firstRingKm;
        return new SearchLocation(
            new SearchPoint(Math.Round(scope.Origin.Lat, OriginDecimals), Math.Round(scope.Origin.Lon, OriginDecimals)),
            OriginSourceName(scope.OriginSource), scope.RadiusKm, isExpanded ? firstRingKm : null, isExpanded,
            scope.IsManual ? "MANUAL" : "AUTO");
    }

    /// <summary>
    /// SRCH-03.1–03.3: the place applied from the query, the best category, the brand, a "Did you mean …?" (a place
    /// before a category), each with its confidence. A browse (no query) shows the browsed category.
    /// </summary>
    private static QuerySummary SummaryOf(SearchAnswer answer, QueryVocabulary vocabulary)
    {
        var lang = answer.Query.Lang;
        var interpretation = answer.Interpretation;
        if (interpretation is null) return BrowseSummaryOf(answer.Query, vocabulary);

        var category = interpretation.Categories.FirstOrDefault();
        return new QuerySummary(
            interpretation.Raw,
            interpretation.Normalized,
            interpretation.DetectedLocale,
            SearchCards.IntentName(interpretation.Intent),
            SearchCards.Rounded(interpretation.IntentConfidence),
            interpretation.Location is { } place
                ? new InterpretedPlace(place.LocalityId, SearchCards.NameIn(lang, place.NameEn, place.NameKn),
                    OriginSourceName(OriginSource.QueryText), SearchCards.Rounded(place.Confidence))
                : null,
            category is null
                ? null
                : new InterpretedCategoryName(category.Id,
                    SearchCards.NameOf(vocabulary.CategoriesById[category.Id], lang),
                    SearchCards.Rounded(category.Confidence)),
            interpretation.Brand is { } brand
                ? new InterpretedBrandName(brand.Name, SearchCards.Rounded(brand.Confidence))
                : null,
            DidYouMeanOf(interpretation, vocabulary, lang),
            interpretation.IsUncertain)
        {
            Rental = interpretation.Rental is { } rental ? rental.IsHome ? RentalKinds.Home : RentalKinds.Item : null,
            SearchedFor = interpretation.SearchedFor?.Shown
        };
    }

    private static QuerySummary BrowseSummaryOf(SearchQuery query, QueryVocabulary vocabulary)
    {
        // Only the home's "Nearby" browses without a category: the search refuses any other empty query without one.
        var browsed = query.Filters.CategoryId is { } categoryId ? vocabulary.CategoriesById[categoryId] : null;
        return new QuerySummary("", "", null, SearchCards.IntentName(QueryIntent.CategoryBrowse), 1, null,
            browsed is null
                ? null
                : new InterpretedCategoryName(browsed.Id, SearchCards.NameOf(browsed, query.Lang), 1),
            null, null, false);
    }

    private static DidYouMean? DidYouMeanOf(QueryInterpretation interpretation, QueryVocabulary vocabulary,
        string lang)
    {
        if (interpretation.LocationSuggestion is { } place)
            return new DidYouMean("LOCATION", place.LocalityId, SearchCards.NameIn(lang, place.NameEn, place.NameKn),
                SearchCards.Rounded(place.Confidence));
        return interpretation.CategorySuggestion is { } category
            ? new DidYouMean("CATEGORY", category.Id, SearchCards.NameOf(vocabulary.CategoriesById[category.Id], lang),
                SearchCards.Rounded(category.Confidence))
            : null;
    }

    private static string OriginSourceName(OriginSource source) => source switch
    {
        OriginSource.QueryText => "QUERY_TEXT",
        OriginSource.Manual => "MANUAL",
        _ => "DEVICE"
    };
}
