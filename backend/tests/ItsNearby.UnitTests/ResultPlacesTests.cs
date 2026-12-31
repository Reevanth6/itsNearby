using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// DEC-114 (ST-060 design §23.18): an offer that names what was asked for comes first, then the businesses of that
/// kind, then what is only related, and last what may sell it. Scores count only inside a place.
/// </summary>
public sealed class ResultPlacesTests
{
    /// <summary>"plumber": it names a category, and has no other word.</summary>
    private static readonly ResultPlaces PlumberSearch = new()
    {
        HasWords = true,
        NamedCategoryIds = new HashSet<Guid> { Plumbing }
    };

    /// <summary>"himalaya facewash": words that name no category.</summary>
    private static readonly ResultPlaces WordSearch = new() { HasWords = true };

    private static SearchCandidate TextOffer => Offer() with { MatchesTitle = false, MatchesText = true };

    private static SearchCandidate PlumbingOffer => TextOffer with { CategoryIds = [Plumbing] };

    [Fact]
    public void A_plumber_comes_before_a_shops_offer_that_only_belongs_to_plumbing()
    {
        // Q6: a grocer's "Tap and pipe fitting" came first and the plumber next door fourth.
        var tapFitting = PlumbingOffer with { MatchScore = 1, DistanceKm = 0.1 };
        var rice = TextOffer with { CategoryIds = [Fans], MatchScore = 1, DistanceKm = 0.1 };
        var plumber = Branch(distanceKm: 4.9, matchScore: 0.2) with { CategoryIds = [Plumbing] };
        var namedPlumber = PlumbingOffer with { MatchesTitle = true, MatchScore = 0.1, DistanceKm = 4.9 };

        var ranked = new SearchRanker(Options()).Rank([rice, tapFitting, plumber, namedPlumber],
            Context(isProductSearch: false) with { Places = PlumberSearch });

        Assert.Equal([namedPlumber.Id, plumber.Id, tapFitting.Id, rice.Id],
            ranked.Select(result => result.Candidate.Id));
    }

    [Fact]
    public void An_offer_names_what_was_asked_when_every_word_is_in_its_title_or_nothing_was_typed()
    {
        Assert.Equal(ResultPlace.NamedOffer, PlumberSearch.PlaceOf(Offer() with { CategoryIds = [Fans] }));
        Assert.Equal(ResultPlace.NamedOffer, WordSearch.PlaceOf(Offer()));
        Assert.Equal(ResultPlace.NamedOffer, new ResultPlaces().PlaceOf(Offer() with { MatchesTitle = false }));
    }

    [Fact]
    public void A_word_that_named_the_offers_category_counts_as_being_in_its_title_beside_another_word()
    {
        // "havells fan" and a "Havells Festiva" filed under Fans; not one filed elsewhere, and never "fan" alone.
        var festiva = TextOffer with { MatchesOtherWords = true, CategoryIds = [Plumbing] };

        Assert.Equal(ResultPlace.NamedOffer, PlumberSearch.PlaceOf(festiva));
        Assert.Equal(ResultPlace.LooselyRelated, PlumberSearch.PlaceOf(festiva with { CategoryIds = [Fans] }));
        Assert.Equal(ResultPlace.RelatedOffer, PlumberSearch.PlaceOf(festiva with { MatchesOtherWords = false }));
    }

    [Fact]
    public void Without_a_category_named_an_offer_with_the_words_in_its_text_is_related_and_a_resembling_one_loosely()
    {
        Assert.Equal(ResultPlace.RelatedOffer, WordSearch.PlaceOf(TextOffer));
        Assert.Equal(ResultPlace.LooselyRelated, WordSearch.PlaceOf(TextOffer with { MatchesText = false }));
    }

    [Fact]
    public void A_business_is_what_was_asked_for_in_a_named_category_or_when_none_is_named()
    {
        var plumber = Branch() with { CategoryIds = [Plumbing] };
        var electrician = Branch() with { CategoryIds = [Fans] };

        Assert.Equal(ResultPlace.Business, PlumberSearch.PlaceOf(plumber));
        Assert.Equal(ResultPlace.LooselyRelated, PlumberSearch.PlaceOf(electrician));
        Assert.Equal(ResultPlace.Business, WordSearch.PlaceOf(electrician));
    }

    [Fact]
    public void A_business_searched_for_by_its_name_is_what_was_asked_for_whatever_its_category()
    {
        // "ravi electricals"; but not a motor repairer called "… pipes" for "pipe".
        var elsewhere = Branch(matchesTitle: true) with { CategoryIds = [Fans] };

        Assert.Equal(ResultPlace.Business, PlumberSearch.PlaceOf(elsewhere with { MatchesOtherWords = true }));
        Assert.Equal(ResultPlace.LooselyRelated, PlumberSearch.PlaceOf(elsewhere));
        Assert.Equal(ResultPlace.LooselyRelated,
            PlumberSearch.PlaceOf(elsewhere with { MatchesTitle = false, MatchesOtherWords = true }));
    }

    [Fact]
    public void A_branch_matching_only_by_category_may_sell_a_product_and_provides_a_service()
    {
        // 01 §3.3: it "may sell" a product; for a service, the category is what it does. SRCH-01.1: it is last.
        var product = WordSearch with { HasPotentialSellers = true };
        var branch = Branch();

        Assert.Equal((ResultKind.PotentialSeller, ResultPlace.MaySell),
            (product.KindOf(branch), product.PlaceOf(branch)));
        Assert.Equal(ResultKind.Provider, WordSearch.KindOf(branch));
        Assert.Equal(ResultKind.Provider, product.KindOf(Branch(matchesTitle: true)));
        Assert.Equal(ResultKind.ExactOffer, product.KindOf(TextOffer));
        Assert.Equal(ResultPlace.MaySell, Enum.GetValues<ResultPlace>().Max());
    }

    [Fact]
    public void When_shops_are_asked_for_they_come_first_then_who_only_comes_to_you()
    {
        // DEC-110, whatever their categories; the offers after them keep their own places.
        var shops = PlumberSearch with { ListsShops = true };

        Assert.Equal(ResultPlace.Shop, shops.PlaceOf(Branch()));
        Assert.Equal(ResultPlace.VisitingBusiness, shops.PlaceOf(Branch(distanceKm: null)));
        Assert.Equal(ResultPlace.RelatedOffer, shops.PlaceOf(PlumbingOffer));
        Assert.True(ResultPlace.VisitingBusiness < ResultPlace.NamedOffer);
    }

    [Fact]
    public void Sorted_by_price_every_offer_keeps_one_place()
    {
        // 01 §3.5: a quote whose title has the words would else stand before a price whose title hasn't.
        var byPrice = PlumberSearch with { ComparesPrices = true };

        Assert.Equal(ResultPlace.NamedOffer, byPrice.PlaceOf(PlumbingOffer));
        Assert.Equal(ResultPlace.NamedOffer, byPrice.PlaceOf(TextOffer with { MatchesText = false }));
    }

    [Fact]
    public void The_places_are_those_of_the_searchs_own_plan()
    {
        var places = ResultPlaces.Of(PlanOf("havels ceiling fan"));

        Assert.True(places.HasWords);
        Assert.Equal([Fans], places.NamedCategoryIds);
        Assert.Equal((true, false, false), (places.HasPotentialSellers, places.ListsShops, places.ComparesPrices));
        Assert.False(ResultPlaces.Of(PlanOf("plumber")).HasPotentialSellers);
        Assert.Equal((false, true), HasSellersOrShops("fan shop"));
        Assert.True(ResultPlaces.Of(PlanOf("plumber", SearchSort.PriceLow)).ComparesPrices);
        Assert.False(ResultPlaces.Of(SearchPlanner.PlanOf(null, new SearchQuery(), Origin, Prepared, Now)).HasWords);
    }

    [Theory]
    [InlineData("havels ceiling fan", "havels")]
    [InlineData("ceiling fan", "")]
    [InlineData("nalli repair whitefield", "")] // the place left the words
    [InlineData("tooth brush soft", "soft")] // a phrase that names a category is no other word
    [InlineData("ravi electricals", "")] // no category named: there are no words beside one
    public void The_other_words_are_those_that_named_no_category(string query, string otherWords)
    {
        Assert.Equal(otherWords, string.Join(' ', PlanOf(query).OtherKeywords.Select(forms => forms[0])));
    }

    [Theory]
    [InlineData(ResultPlace.Shop, "BUSINESS")]
    [InlineData(ResultPlace.VisitingBusiness, "BUSINESS")]
    [InlineData(ResultPlace.NamedOffer, "NAMED")]
    [InlineData(ResultPlace.Business, "BUSINESS")]
    [InlineData(ResultPlace.RelatedOffer, "RELATED")]
    [InlineData(ResultPlace.LooselyRelated, "RELATED")]
    [InlineData(ResultPlace.MaySell, "MAY_SELL")]
    internal void Each_place_has_its_heading(ResultPlace place, string group)
    {
        Assert.Equal(group, SearchCards.GroupName(place));
    }

    [Fact]
    public void A_card_stands_under_its_places_heading_and_keeps_its_kind()
    {
        var ranked = new SearchRanker(Options()).Rank([PlumbingOffer],
            Context(isProductSearch: false) with { Places = PlumberSearch });

        var card = SearchCards.CardOf(ranked.Single(), new CardContext("en", Prepared, Now));

        Assert.Equal(("RELATED", "EXACT_OFFER"), (card.Group, card.ResultKind));
    }

    private static (bool HasPotentialSellers, bool ListsShops) HasSellersOrShops(string query)
    {
        var places = ResultPlaces.Of(PlanOf(query));
        return (places.HasPotentialSellers, places.ListsShops);
    }

    private static SearchPlan PlanOf(string query, SearchSort sort = SearchSort.Relevance) =>
        SearchPlanner.PlanOf(Interpret(query), new SearchQuery { Q = query, Sort = sort }, Origin, Prepared, Now);
}
