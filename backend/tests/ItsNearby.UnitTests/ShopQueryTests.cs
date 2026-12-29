using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-012, BUG-011 (DEC-110): a query with "shop" in it asks for shops. The word needn't be in their documents, and
/// they come before what they sell.
/// </summary>
public sealed class ShopQueryTests
{
    private readonly SearchRanker ranker = new(Options());

    [Theory]
    [InlineData("fan shop", "fan", "fan shop")]
    [InlineData("shop for ceiling fan", "shop for ceiling fan", "shop for ceiling fan")] // "for" isn't the catalog's
    [InlineData("saree store near me", "saree", "saree store")]
    [InlineData("tooth brush shop", "tooth brush", "tooth brush shop")]
    [InlineData("fan shop in whitefield", "fan", "fan shop")]
    [InlineData("saree rent shop", "saree rent", "saree rent shop")] // "rent" is no part of a name
    [InlineData("lakshmi store", "lakshmi store", "lakshmi store")] // it may be a name
    [InlineData("lakshmi saree store", "lakshmi saree store", "lakshmi saree store")]
    [InlineData("shop", "shop", "shop")] // nothing else to search for
    [InlineData("shop store", "shop store", "shop store")]
    [InlineData("fan angadi", "fan", "fan")] // Kannada's "shop" always leaves, as before
    public void A_shop_word_beside_words_the_catalog_knows_is_no_keyword(
        string query, string keywords, string normalized)
    {
        var read = Interpret(query);

        Assert.True(read.AsksForShop);
        Assert.Equal(keywords, string.Join(' ', read.Keywords.Select(keyword => keyword.Text)));
        Assert.Equal(normalized, read.Normalized);
    }

    [Theory]
    [InlineData("fans")]
    [InlineData("stove")] // sounds like "store" to nobody who types it
    [InlineData("plumber near me")]
    public void Other_queries_ask_for_no_shop(string query)
    {
        Assert.False(Interpret(query).AsksForShop);
    }

    [Fact]
    public void A_place_with_a_shop_word_in_its_name_asks_for_no_shop()
    {
        var vocabulary = new QueryVocabulary(Source with
        {
            Localities = [.. Source.Localities, new VocabularyLocality(Guid.CreateVersion7(), "Store Street", null, [],
                12.97, 77.59, false, 0)]
        });

        var read = QueryInterpreter.Interpret("fan in store street", vocabulary, new SearchQueryOptions());

        Assert.Equal(("Store Street", false), (read.Location?.NameEn, read.AsksForShop));
    }

    [Fact]
    public void A_category_named_with_its_shop_word_still_matches_by_all_of_it()
    {
        // "medical shop" is an alias of Pharmacy; "medical" alone is none.
        var read = Interpret("medical shop");

        Assert.Equal([Pharmacy], CategoryIds(read));
        Assert.Equal("medical", Assert.Single(read.Keywords).Text);
        Assert.Equal("kn-Latn", Interpret("fan angadi").DetectedLocale);
    }

    [Theory]
    [InlineData("fan shop", true)]
    [InlineData("ceiling fan", false)]
    [InlineData("crompton shop", false)] // a brand's shop: its offers are what is wanted, first (D002)
    [InlineData("havels hs1200 shop", false)]
    [InlineData("angadi in whitefield", false)] // only a place is left: it lists what is there, as before
    public void A_query_that_asks_for_shops_and_no_brand_lists_shops(string query, bool listsShops)
    {
        Assert.Equal(listsShops, PlanOf(query).ListsShops);
    }

    [Fact]
    public void Shops_are_not_listed_first_when_they_may_not_be_shown_or_the_lowest_price_is_wanted()
    {
        Assert.False(PlanOf("fan shop", change: query => query with { Sort = SearchSort.PriceLow }).ListsShops);
        Assert.True(PlanOf("fan shop", change: query => query with { Sort = SearchSort.Distance }).ListsShops);
        Assert.False(PlanOf("fan shop", new SearchFilters { MaxPrice = 100 }).ListsShops);
        Assert.False(PlanOf("fan shop", new SearchFilters { ResultKinds = [ResultKind.ExactOffer] }).ListsShops);
        Assert.False(PlanOf("fan shop", new SearchFilters { ResultKinds = [ResultKind.PotentialSeller] }).ListsShops);
        Assert.True(PlanOf("fan shop", new SearchFilters { ResultKinds = [ResultKind.Provider] }).ListsShops);
        Assert.False(SearchPlanner.PlanOf(null, new SearchQuery(), Origin, Prepared, Now).ListsShops);
    }

    [Fact]
    public void Shops_come_before_offers_and_none_only_may_sell()
    {
        // BUG-011: the packets of atta 20 km away came before the grocery store 0.4 km away.
        var farOffer = Offer(distanceKm: 4.9);
        var nearShop = Branch(distanceKm: 0.4, matchScore: 0.5);

        var ranked = ranker.Rank([farOffer, nearShop], Context() with { ListsShops = true });

        Assert.Equal([(nearShop.Id, ResultKind.Provider), (farOffer.Id, ResultKind.ExactOffer)],
            ranked.Select(result => (result.Candidate.Id, result.Kind)));
    }

    [Fact]
    public void A_shop_on_the_list_is_not_shown_again_for_its_offers()
    {
        var shop = Guid.CreateVersion7();
        var elsewhere = Offer();

        var ranked = ranker.Rank([Offer(shop), Offer(shop), Branch(shop), elsewhere],
            Context() with { ListsShops = true });

        Assert.Equal([shop, elsewhere.Id], ranked.Select(result => result.Candidate.Id));
    }

    [Fact]
    public void Only_shops_make_a_ring_enough_when_they_are_asked_for()
    {
        // Three packets of atta no longer end the search; and ten shops, as for a thing, would send it too far.
        var shop = Branch();
        var weakShop = Branch(matchScore: 0.4);
        var ring = new SearchRing(5, [Offer(), Offer(), Offer(), shop, weakShop]);
        var expansion = Options().Expansion;

        Assert.Equal(new RingCount(5, 1, 1), RingCount.Of(ring, expansion.MinRelevance, listsShops: true));
        Assert.Equal(new RingCount(5, 4, 3), RingCount.Of(ring, expansion.MinRelevance, listsShops: false));
        Assert.False(expansion.IsEnough(new RingCount(5, 2, 2)));
        Assert.True(expansion.IsEnough(new RingCount(5, 3, 3)));
    }

    private static SearchPlan PlanOf(string query, SearchFilters? filters = null,
        Func<SearchQuery, SearchQuery>? change = null)
    {
        var search = new SearchQuery { Q = query, Filters = filters ?? new SearchFilters() };
        return SearchPlanner.PlanOf(Interpret(query), change?.Invoke(search) ?? search, Origin, Prepared, Now);
    }
}
