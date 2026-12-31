using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// The response's parts from ranked results and the interpretation (03 §4.7): result cards, with only the fields each
/// kind may carry (SRCH-05.1, LOC-05.1), and the query summary with each component's confidence (SRCH-03.3).
/// </summary>
internal static class SearchCards
{
    public const string FirstParty = "FIRST_PARTY";
    private const string Currency = "INR";

    // API-21.0 contactAccess values, as the profile's (Provider's ContactAccess).
    private const string ContactAccessSignInRequired = "SIGN_IN_REQUIRED";
    private const string ContactAccessAvailable = "AVAILABLE";
    private const int DistanceDecimals = 2;
    private const int ConfidenceDecimals = 2;

    /// <summary>The web's copy (<c>trust.notConfirmed</c>), so both clients say the same.</summary>
    private static readonly IReadOnlyDictionary<string, string> AvailabilityDisclaimer = new Dictionary<string, string>
    {
        ["en"] = "Product availability not confirmed",
        ["kn"] = "ಉತ್ಪನ್ನದ ಲಭ್ಯತೆ ದೃಢೀಕರಿಸಲಾಗಿಲ್ಲ"
    };

    public static ResultCard CardOf(RankedResult result, CardContext context)
    {
        var candidate = result.Candidate;
        var isOffer = result.Kind == ResultKind.ExactOffer;
        // LOC-05.1: a service-area-only provider never has a distance, whatever the document holds.
        var distanceKm = candidate.LocationType == SearchDocumentValues.ServiceAreaOnly ? null : candidate.DistanceKm;
        var card = new ResultCard
        {
            ResultKind = KindName(result.Kind),
            Group = GroupName(result.Position.Place),
            Source = FirstParty,
            BranchId = candidate.BranchId,
            BusinessId = candidate.BusinessId,
            Name = isOffer ? null : NameIn(context.Lang, candidate.Title, candidate.TitleKn),
            LocationType = candidate.LocationType,
            DistanceKm = distanceKm is { } kilometres ? Math.Round(kilometres, DistanceDecimals) : null,
            CoversYourArea = distanceKm is null && candidate.CoversOrigin ? true : null,
            Categories = CategoriesOf(candidate, context),
            IsStay = IsStay(candidate, context.Vocabulary) ? true : null,
            IsVerifiedProvider = candidate.IsVerifiedProvider,
            ManagementStatus = candidate.ManagementStatus,
            Rating = candidate.ReviewCount > 0 && candidate.RatingAvg is { } average
                ? new CardRating(new CardPlatformRating((double)average, candidate.ReviewCount))
                : null
        };
        return result.Kind switch
        {
            ResultKind.ExactOffer => WithOffer(card, candidate, context),
            ResultKind.PotentialSeller => card with
            {
                AvailabilityConfirmed = false,
                Disclaimer = AvailabilityDisclaimer[context.Lang]
            },
            _ => card
        };
    }

    /// <summary>
    /// 07 SR-2 step 4, 03 §4.7: the branch's details as the profile has them now, which win over the document's (its
    /// name, slug, management status). An offer card's name is its branch's. A potential seller's card shows no hours
    /// or live status, nor contacts (03 §4.7). Nothing here is a point or an address (LOC-05.1); the primary phone and
    /// Directions are for a caller who may view contacts only (ADR-12, API-21.0, ST-041), and only to a branch the
    /// profile says has a public location, which is newer than the document's (LOC-05). Whether the location is
    /// approximate goes beside a distance only, so never on a service-area-only card (ST-051 UX §12).
    /// ST-060 design §23.4.4 (S-16): the profile's location type wins too, so a branch that became service-area-only
    /// shows no distance before its offers' documents are rewritten (lesson: a privacy decision reads the hydrated
    /// source). S-9: an offer of a business that isn't MANAGED shows no stock, by the profile's management status.
    /// </summary>
    public static ResultCard WithBranch(ResultCard card, ResultKind kind, BranchCard branch, bool mayViewContacts)
    {
        var isServiceAreaOnly = branch.LocationType == SearchDocumentValues.ServiceAreaOnly;
        var distanceKm = isServiceAreaOnly ? null : card.DistanceKm;
        var named = card with
        {
            Name = branch.Name,
            LocationType = isServiceAreaOnly ? branch.LocationType : card.LocationType,
            DistanceKm = distanceKm,
            IsLocationApproximate = distanceKm is null ? null : branch.IsLocationApproximate,
            Slug = branch.Slug,
            LocalityName = branch.LocalityName,
            ManagementStatus = branch.ManagementStatus,
            OperationalStatus = branch.OperationalStatus
        };
        if (kind == ResultKind.PotentialSeller) return named;
        if (kind == ResultKind.ExactOffer && branch.ManagementStatus != SearchDocumentValues.Managed)
            named = named with { Stock = null, AvailabilityConfirmed = false };

        return named with
        {
            OpenNow = branch.OpenNow,
            TodayHours = branch.TodayHours.Select(hours => new ResultCardHours(hours.OpensAt, hours.ClosesAt)).ToList(),
            LiveStatus = branch.LiveStatus is { } live
                ? new ResultCardLiveStatus(live.Status, live.SetAt, live.ExpiresAt, live.IsCurrent)
                : null,
            ContactAccess = mayViewContacts ? ContactAccessAvailable : ContactAccessSignInRequired,
            HasPhone = branch.HasPhone,
            PrimaryPhone = mayViewContacts ? branch.PrimaryPhone : null,
            DirectionsAvailable = mayViewContacts && branch.LocationType != SearchDocumentValues.ServiceAreaOnly
        };
    }

    public static string KindName(ResultKind kind) => kind switch
    {
        ResultKind.ExactOffer => "EXACT_OFFER",
        ResultKind.Provider => "PROVIDER",
        _ => "POTENTIAL_SELLER"
    };

    /// <summary>Every place's heading (DEC-114); places next to each other may share one.</summary>
    public static string GroupName(ResultPlace place) => place switch
    {
        ResultPlace.NamedOffer => "NAMED",
        ResultPlace.Shop or ResultPlace.VisitingBusiness or ResultPlace.Business => "BUSINESS",
        ResultPlace.MaySell => "MAY_SELL",
        _ => "RELATED"
    };

    public static string IntentName(QueryIntent intent) => intent switch
    {
        QueryIntent.Product => "PRODUCT",
        QueryIntent.Service => "SERVICE",
        QueryIntent.CategoryBrowse => "CATEGORY_BROWSE",
        QueryIntent.ProviderName => "PROVIDER_NAME",
        _ => "MIXED"
    };

    public static double Rounded(double confidence) => Math.Round(confidence, ConfidenceDecimals);

    public static string NameIn(string lang, string nameEn, string? nameKn) =>
        lang == QueryVocabulary.Kannada && nameKn is not null ? nameKn : nameEn;

    public static string NameOf(VocabularyCategory category, string lang) =>
        NameIn(lang, category.NameEn, category.NameKn);

    /// <summary>An offer's title, brand, model, price and stock, with their freshness (01 §5.4, 03 §4.7).</summary>
    private static ResultCard WithOffer(ResultCard card, SearchCandidate candidate, CardContext context)
    {
        var windows = SearchRanker.FreshnessWindowsOf(candidate, context.Vocabulary);
        var isManaged = candidate.ManagementStatus == SearchDocumentValues.Managed;
        var stockFreshness = FreshnessLabels.StateOf(candidate.StockConfirmedAt, windows.StockFreshFor,
            context.RankedAt, isManaged);
        return card with
        {
            OfferId = candidate.Id,
            CatalogItemId = candidate.CatalogItemId,
            OfferSlug = OfferSlug.Of(candidate.Title),
            Title = NameIn(context.Lang, candidate.Title, candidate.TitleKn),
            Brand = candidate.Brand,
            Model = candidate.Model,
            Price = candidate.PriceType is { } priceType ? PriceOf(priceType, candidate, windows, context) : null,
            Stock = candidate.StockStatus is { } stockStatus
                ? new CardStock(stockStatus, AsUtc(candidate.StockConfirmedAt), FreshnessLabels.Of(stockFreshness))
                : null,
            AvailabilityConfirmed = SearchRanker.IsAvailabilityConfirmed(candidate, stockFreshness),
            Rental = context.Rentals?.GetValueOrDefault(candidate.Id) is { } rental ? RentalOf(rental) : null
        };
    }

    private static CardRental RentalOf(RentalCard rental) =>
        new(rental.Availability.State, rental.Availability.AvailableFrom, rental.Availability.ConfirmedAt,
            rental.Minimum, rental.MinimumPeriod, rental.Papers)
        {
            Stay = rental.Stay is { } stay ? new CardStay(stay.For, stay.Included) : null
        };

    /// <summary>By the document's first category, the business's primary one or the offer's own.</summary>
    private static bool IsStay(SearchCandidate candidate, QueryVocabulary vocabulary) =>
        candidate.CategoryIds is [var first, ..] && vocabulary.CategoriesById.TryGetValue(first, out var category)
        && category.IsStay;

    /// <summary>
    /// A QUOTE has no number at all (01 §5.2); the other types take the page's price details when the document still
    /// has them (§13.6), the unit in Kannada for a <c>kn</c> request when the provider gave one.
    /// </summary>
    private static CardPrice PriceOf(string priceType, SearchCandidate candidate, CategoryFreshness windows,
        CardContext context)
    {
        var freshness = FreshnessLabels.Of(FreshnessLabels.StateOf(candidate.PriceConfirmedAt, windows.PriceFreshFor,
            context.RankedAt, candidate.ManagementStatus == SearchDocumentValues.Managed));
        if (priceType == SearchDocumentValues.QuotePrice)
            return new CardPrice(priceType, null, Currency, AsUtc(candidate.PriceConfirmedAt), freshness);

        var details = context.OfferPrices?.GetValueOrDefault(candidate.Id);
        return new CardPrice(priceType, candidate.PriceAmount, Currency, AsUtc(candidate.PriceConfirmedAt), freshness,
            details?.MaxAmount, UnitIn(context.Lang, details), details?.MinHours);
    }

    private static string? UnitIn(string lang, OfferPriceDetails? details) =>
        details?.Unit is { } unit ? NameIn(lang, unit, details.UnitKn) : null;

    private static IReadOnlyList<CardCategory> CategoriesOf(SearchCandidate candidate, CardContext context) =>
        candidate.CategoryIds
            .Select(id => context.Vocabulary.CategoriesById.GetValueOrDefault(id))
            .OfType<VocabularyCategory>()
            .Select(category => new CardCategory(category.Id, NameOf(category, context.Lang)))
            .ToList();

    private static DateTimeOffset? AsUtc(DateTime? utc) =>
        utc is { } value ? new DateTimeOffset(value, TimeSpan.Zero) : null;
}

/// <summary>
/// What every card of a page shares: the language, the vocabulary for names and windows, the moment, and the page's
/// offers' price details (none when a page has no offers).
/// </summary>
internal sealed record CardContext(string Lang, QueryVocabulary Vocabulary, DateTimeOffset RankedAt,
    IReadOnlyDictionary<Guid, OfferPriceDetails>? OfferPrices = null)
{
    /// <summary>The page's rentals (ST-112), as Catalog has them now; null when none was asked for.</summary>
    public IReadOnlyDictionary<Guid, RentalCard>? Rentals { get; init; }
}
