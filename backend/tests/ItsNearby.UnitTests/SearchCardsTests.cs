using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// Result cards (ST-032; 03 §4.7 ResultCard): each kind carries only its own fields (SRCH-05.1), service areas never
/// a distance (LOC-05.1), and freshness per fact (01 §5.4).
/// </summary>
public sealed class SearchCardsTests
{
    private static readonly SearchRanker Ranker = new(Options());

    private static readonly CardContext English = new("en", TestVocabulary.Prepared, Now);

    [Fact]
    public void An_exact_offer_card_has_its_title_brand_model_price_and_stock_with_their_freshness()
    {
        var offer = Offer(distanceKm: 1.23456) with
        {
            CatalogItemId = Guid.CreateVersion7(),
            Brand = "Havells",
            Model = "Stealth Air 1200mm",
            CategoryIds = [TestVocabulary.Fans],
            PriceType = "FIXED",
            PriceAmount = 2400,
            PriceConfirmedAt = Now.AddDays(-2).UtcDateTime,
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddDays(-4).UtcDateTime,
            IsVerifiedProvider = true
        };

        var card = CardOf(offer);

        Assert.Equal(("EXACT_OFFER", "FIRST_PARTY", offer.Id, offer.CatalogItemId), (card.ResultKind, card.Source,
            card.OfferId, card.CatalogItemId));
        Assert.Equal(("Havells ceiling fan", "Havells", "Stealth Air 1200mm"), (card.Title, card.Brand, card.Model));
        Assert.Null(card.Name);
        Assert.Equal(1.23, card.DistanceKm);
        Assert.Null(card.CoversYourArea);
        Assert.Equal(new CardPrice("FIXED", 2400, "INR", Now.AddDays(-2), "FRESH"), card.Price);
        Assert.Equal(new CardStock("IN_STOCK", Now.AddDays(-4), "AGING"), card.Stock);
        // Stock 4 days old against a 72 h window: shown, but not "available" (03 §4.7).
        Assert.False(card.AvailabilityConfirmed);
        Assert.Null(card.Disclaimer);
        Assert.Equal([new CardCategory(TestVocabulary.Fans, "Fans")], card.Categories);
        Assert.False(card.IsSponsored);
    }

    [Fact]
    public void Fresh_stock_that_is_in_confirms_availability()
    {
        var card = CardOf(Offer() with { StockStatus = "LOW_STOCK", StockConfirmedAt = Now.AddHours(-3).UtcDateTime });

        Assert.True(card.AvailabilityConfirmed);
        Assert.Null(card.Price);
    }

    [Theory]
    [InlineData("en", "month")]
    [InlineData("kn", "ತಿಂಗಳು")]
    public void A_price_shows_its_range_its_unit_in_the_requests_language_and_its_minimum_hours(string lang,
        string unit)
    {
        // ST-060 design §13.6 (A-12): the page's price details, read for its offers only.
        var range = Offer() with { PriceType = "STARTING_AT", PriceAmount = 299 };
        var hourly = Offer() with { PriceType = "HOURLY", PriceAmount = 400 };
        var context = new CardContext(lang, TestVocabulary.Prepared, Now, new Dictionary<Guid, OfferPriceDetails>
        {
            [range.Id] = new(999, "month", "ತಿಂಗಳು", null),
            [hourly.Id] = new(null, null, null, 2)
        });

        var rangePrice = CardOf(range, context).Price!;
        var hourlyPrice = CardOf(hourly, context).Price!;

        Assert.Equal((299m, 999m, unit), (rangePrice.Amount, rangePrice.MaxAmount, rangePrice.Unit));
        Assert.Equal((400m, (string?)null, 2), (hourlyPrice.Amount, hourlyPrice.Unit, hourlyPrice.MinHours));
    }

    [Fact]
    public void A_unit_without_kannada_is_shown_in_english_and_an_offer_without_details_shows_none()
    {
        var withUnit = Offer() with { PriceType = "FIXED", PriceAmount = 1500 };
        var withoutDetails = Offer() with { PriceType = "FIXED", PriceAmount = 80 };
        var context = new CardContext("kn", TestVocabulary.Prepared, Now, new Dictionary<Guid, OfferPriceDetails>
        {
            [withUnit.Id] = new(null, "session", null, null)
        });

        Assert.Equal("session", CardOf(withUnit, context).Price!.Unit);
        Assert.Equal(new CardPrice("FIXED", 80, "INR", null, "STALE"), CardOf(withoutDetails, context).Price);
    }

    [Fact]
    public void A_quote_shows_no_price_details_even_when_the_document_has_some()
    {
        // 01 §5.2: "Price on request" carries no number at all.
        var quote = Offer() with { PriceType = "QUOTE", PriceAmount = 999 };
        var context = English with
        {
            OfferPrices = new Dictionary<Guid, OfferPriceDetails> { [quote.Id] = new(1999, "visit", null, 2) }
        };

        Assert.Equal(new CardPrice("QUOTE", null, "INR", null, "STALE"), CardOf(quote, context).Price);
    }

    [Fact]
    public void A_quote_has_no_amount_and_a_price_never_confirmed_is_stale()
    {
        var card = CardOf(Offer() with { PriceType = "QUOTE", PriceAmount = 999 });

        Assert.Equal(new CardPrice("QUOTE", null, "INR", null, "STALE"), card.Price);
        Assert.Null(card.Stock);
    }

    [Fact]
    public void An_unmanaged_listing_shows_its_facts_as_stale()
    {
        // 01 §5.4: an unmanaged listing's data is never shown as current.
        var card = CardOf(Offer() with
        {
            ManagementStatus = "UNMANAGED",
            PriceType = "FIXED",
            PriceAmount = 100,
            PriceConfirmedAt = Now.AddHours(-1).UtcDateTime
        });

        Assert.Equal("STALE", card.Price!.Freshness);
        Assert.Equal("UNMANAGED", card.ManagementStatus);
    }

    [Fact]
    public void A_potential_seller_card_has_no_price_stock_or_model_and_says_availability_is_not_confirmed()
    {
        // SRCH-05.1: even when its document has offer-like facts, a branch that "may sell" shows none of them.
        var branch = Branch() with
        {
            Brand = "Havells",
            Model = "X",
            PriceType = "FIXED",
            PriceAmount = 10,
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.UtcDateTime,
            CatalogItemId = Guid.CreateVersion7()
        };

        var card = CardOf(branch);

        Assert.Equal("POTENTIAL_SELLER", card.ResultKind);
        Assert.Equal("Ravi Electricals", card.Name);
        Assert.Null(card.Title);
        Assert.Null(card.OfferId);
        Assert.Null(card.CatalogItemId);
        Assert.Null(card.Brand);
        Assert.Null(card.Model);
        Assert.Null(card.Price);
        Assert.Null(card.Stock);
        Assert.False(card.AvailabilityConfirmed);
        Assert.Equal("Product availability not confirmed", card.Disclaimer);
    }

    [Fact]
    public void Kannada_cards_use_kannada_names_and_copy_where_they_exist()
    {
        var context = English with { Lang = "kn" };
        var branch = Branch() with
        {
            TitleKn = "ರವಿ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್",
            CategoryIds = [TestVocabulary.Plumbing,
            TestVocabulary.Toothbrushes]
        };

        var card = CardOf(branch, context);

        Assert.Equal("ರವಿ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್", card.Name);
        Assert.Equal("ಉತ್ಪನ್ನದ ಲಭ್ಯತೆ ದೃಢೀಕರಿಸಲಾಗಿಲ್ಲ", card.Disclaimer);
        // Toothbrushes has no Kannada name yet: its English one is shown.
        Assert.Equal(["ಕೊಳಾಯಿ", "Toothbrushes"], card.Categories.Select(category => category.Name));
        Assert.Equal("Havells ceiling fan", CardOf(Offer(), context).Title);
    }

    [Fact]
    public void A_provider_card_has_its_name_and_no_offer_fields_or_disclaimer()
    {
        var card = CardOf(Branch(matchesTitle: true) with { RatingAvg = 4.36m, ReviewCount = 12 });

        Assert.Equal("PROVIDER", card.ResultKind);
        Assert.Null(card.AvailabilityConfirmed);
        Assert.Null(card.Disclaimer);
        Assert.Equal(new CardRating(new CardPlatformRating(4.36, 12)), card.Rating);
    }

    [Fact]
    public void A_card_without_reviews_has_no_rating_and_unknown_categories_are_left_out()
    {
        var card = CardOf(Branch(matchesTitle: true) with
        {
            RatingAvg = 4m,
            ReviewCount = 0,
            CategoryIds = [Guid.CreateVersion7(), TestVocabulary.AcRepair]
        });

        Assert.Null(card.Rating);
        Assert.Equal([new CardCategory(TestVocabulary.AcRepair, "AC repair")], card.Categories);
        Assert.Null(CardOf(Branch(matchesTitle: true) with { ReviewCount = 3 }).Rating);
    }

    [Fact]
    public void A_service_area_only_card_never_has_a_distance_and_says_it_covers_your_area()
    {
        // LOC-05.1: even if a document wrongly held a point, the card shows coverage, never a distance.
        var provider = Branch(distanceKm: 2.4, matchesTitle: true) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            CoversOrigin = true
        };

        var card = CardOf(provider);

        Assert.Null(card.DistanceKm);
        Assert.True(card.CoversYourArea);
        // Only a covering service area matches, but the card never claims coverage the document doesn't have.
        Assert.Null(CardOf(provider with { CoversOrigin = false }).CoversYourArea);
    }

    [Fact]
    public void A_hybrid_shop_shows_its_distance_inside_the_radius_and_its_coverage_beyond_it()
    {
        var inside = Branch(distanceKm: 3, matchesTitle: true) with { LocationType = "HYBRID", CoversOrigin = true };
        var beyond = inside with { DistanceKm = null };

        Assert.Equal((3.0, (bool?)null), (CardOf(inside).DistanceKm, CardOf(inside).CoversYourArea));
        Assert.Equal(((double?)null, true), (CardOf(beyond).DistanceKm, CardOf(beyond).CoversYourArea));
    }

    [Fact]
    public void Every_kind_and_intent_has_its_api_name()
    {
        Assert.Equal(["EXACT_OFFER", "PROVIDER", "POTENTIAL_SELLER"],
            Enum.GetValues<ResultKind>().Select(SearchCards.KindName));
        Assert.Equal(["PRODUCT", "SERVICE", "CATEGORY_BROWSE", "PROVIDER_NAME", "MIXED"],
            new[] { QueryIntent.Product, QueryIntent.Service, QueryIntent.CategoryBrowse, QueryIntent.ProviderName,
                QueryIntent.Mixed }.Select(SearchCards.IntentName));
    }

    [Fact]
    public void A_card_takes_its_branchs_details_from_the_profile_over_the_documents()
    {
        // 07 SR-2 step 4, 03 §4.7, ST-040 slice 2: an offer card's name is its branch's; the profile's management
        // status is newer than the document's.
        var offer = Offer(distanceKm: 1) with { ManagementStatus = "MANAGED" };
        var branch = new BranchCard(offer.BranchId, "Sri Ganesh Electricals", "Koramangala", false,
            [new CardHours("09:00", "13:00"), new CardHours("16:00", "21:00")],
            new CardLiveStatus("BUSY", Now.AddHours(-1), Now.AddHours(1), true), "UNMANAGED", "TEMPORARILY_CLOSED",
            "STOREFRONT", "sri-ganesh-electricals");

        var card = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer, branch, mayViewContacts: false);

        Assert.Equal(("Sri Ganesh Electricals", "Koramangala", "UNMANAGED", "TEMPORARILY_CLOSED"),
            (card.Name, card.LocalityName, card.ManagementStatus, card.OperationalStatus));
        Assert.Equal("sri-ganesh-electricals", card.Slug); // ST-042: the card links to the profile path
        Assert.Equal((false, 2), (card.OpenNow, card.TodayHours!.Count));
        Assert.Equal(new ResultCardHours("16:00", "21:00"), card.TodayHours[1]);
        Assert.Equal(new ResultCardLiveStatus("BUSY", Now.AddHours(-1), Now.AddHours(1), true), card.LiveStatus);
    }

    [Fact]
    public void A_branch_the_profile_says_is_service_area_only_shows_no_distance_whatever_its_document_says()
    {
        // ST-060 design §23.4.4 (S-16): an offer document still at the storefront point before its reindex.
        var offer = Offer(distanceKm: 1.4) with { LocationType = "STOREFRONT" };
        var branch = TestBranchCards.CardOf(offer.BranchId) with
        {
            LocationType = "SERVICE_AREA_ONLY",
            IsLocationApproximate = true
        };

        var card = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer, branch, mayViewContacts: true);

        Assert.Equal(("SERVICE_AREA_ONLY", (double?)null, (bool?)null, false),
            (card.LocationType, card.DistanceKm, card.IsLocationApproximate, card.DirectionsAvailable));
    }

    [Fact]
    public void An_offer_of_a_business_that_isnt_managed_shows_no_stock()
    {
        // Security S-9: by the profile's management status, newer than the document's.
        var offer = Offer() with
        {
            ManagementStatus = "MANAGED",
            StockStatus = "IN_STOCK",
            StockConfirmedAt = Now.AddHours(-1).UtcDateTime
        };
        var managed = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer,
            TestBranchCards.CardOf(offer.BranchId), mayViewContacts: false);

        var unmanaged = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer,
            TestBranchCards.CardOf(offer.BranchId, "UNMANAGED"), mayViewContacts: false);

        Assert.Equal(("IN_STOCK", true), (managed.Stock!.Status, managed.AvailabilityConfirmed));
        Assert.Equal(((CardStock?)null, false, "UNMANAGED"),
            (unmanaged.Stock, unmanaged.AvailabilityConfirmed, unmanaged.ManagementStatus));
    }

    [Fact]
    public void A_card_says_its_distance_is_approximate_only_beside_a_distance()
    {
        // ST-051 UX §12: "~2.4 km" for a point from a geocoded address; a card with no distance says nothing of it.
        var nearby = Branch(distanceKm: 2.4, matchesTitle: true);
        var coveringOnly = nearby with { DistanceKm = null, LocationType = "HYBRID", CoversOrigin = true };
        var approximate = TestBranchCards.CardOf(nearby.BranchId) with { IsLocationApproximate = true };

        Assert.Equal(true, SearchCards.WithBranch(CardOf(nearby), ResultKind.Provider, approximate,
            mayViewContacts: false).IsLocationApproximate);
        Assert.Equal(false, SearchCards.WithBranch(CardOf(nearby), ResultKind.Provider,
            TestBranchCards.CardOf(nearby.BranchId), mayViewContacts: false).IsLocationApproximate);
        Assert.Null(SearchCards.WithBranch(CardOf(coveringOnly), ResultKind.Provider, approximate,
            mayViewContacts: false).IsLocationApproximate);
    }

    [Fact]
    public void A_potential_sellers_card_shows_no_hours_or_live_status()
    {
        // 03 §4.7: openNow, todayHours and liveStatus are for exact offers and providers only.
        var candidate = Branch();
        var card = SearchCards.WithBranch(CardOf(candidate), ResultKind.PotentialSeller,
            TestBranchCards.CardOf(candidate.BranchId) with { PrimaryPhone = "+919876543210" }, mayViewContacts: true);

        Assert.Equal((TestBranchCards.Name, "Koramangala", "sri-ganesh-electricals"),
            (card.Name, card.LocalityName, card.Slug));
        Assert.Equal((null, null, null), ((bool?)card.OpenNow, card.TodayHours, card.LiveStatus));
        // 03 §4.7: contacts only if licensed, and nothing is (ST-041).
        Assert.Equal((null, null, null), (card.ContactAccess, card.PrimaryPhone, (bool?)card.DirectionsAvailable));
    }

    [Fact]
    public void Hours_not_provided_and_no_live_status_leave_the_cards_fields_out()
    {
        // 01 §4.6 "Hours not provided": openNow is absent, not false.
        var offer = Offer(distanceKm: 1);
        var branch = new BranchCard(offer.BranchId, "Shop", null, null, [], null, "MANAGED", "ACTIVE", "STOREFRONT",
            "shop");

        var card = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer, branch, mayViewContacts: false);

        Assert.Equal((null, null), ((bool?)card.OpenNow, card.LiveStatus));
        Assert.Empty(card.TodayHours!);
        Assert.Null(card.LocalityName);
    }

    [Fact]
    public void A_guests_card_asks_for_sign_in_and_has_no_phone_or_directions()
    {
        // ADR-12, API-21.0 (ST-041): the phone is dropped even when the branch read one.
        var offer = Offer(distanceKm: 1);
        var branch = TestBranchCards.CardOf(offer.BranchId) with { PrimaryPhone = "+919876543210" };

        var card = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer, branch, mayViewContacts: false);

        Assert.Equal(("SIGN_IN_REQUIRED", null, false),
            (card.ContactAccess, card.PrimaryPhone, card.DirectionsAvailable));
    }

    [Fact]
    public void A_signed_in_callers_card_has_the_phone_and_directions_to_a_storefront()
    {
        var offer = Offer(distanceKm: 1);
        var branch = TestBranchCards.CardOf(offer.BranchId) with { PrimaryPhone = "+919876543210" };

        var card = SearchCards.WithBranch(CardOf(offer), ResultKind.ExactOffer, branch, mayViewContacts: true);

        Assert.Equal(("AVAILABLE", "+919876543210", true),
            (card.ContactAccess, card.PrimaryPhone, card.DirectionsAvailable));
    }

    [Fact]
    public void A_service_area_providers_card_never_offers_directions()
    {
        // LOC-05, ADR-12: no Directions to a service-area provider, signed in or not; Call stays. The profile's
        // location type decides: a branch that became a service area before its document was rebuilt is one already
        // (architect review ST-041).
        var provider = Branch() with { LocationType = "STOREFRONT" };
        var branch = TestBranchCards.CardOf(provider.BranchId) with
        {
            PrimaryPhone = "+919876543210",
            LocationType = "SERVICE_AREA_ONLY"
        };

        var card = SearchCards.WithBranch(CardOf(provider), ResultKind.Provider, branch, mayViewContacts: true);

        Assert.Equal(("AVAILABLE", "+919876543210", false),
            (card.ContactAccess, card.PrimaryPhone, card.DirectionsAvailable));
    }

    private static ResultCard CardOf(SearchCandidate candidate, CardContext? context = null) =>
        SearchCards.CardOf(Ranker.Rank([candidate], Context()).Single(), context ?? English);
}
