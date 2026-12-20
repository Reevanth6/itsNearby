using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// What retrieval looks for (ST-032; 01 §3.2 steps 9–10): each keyword with its forms, the query's categories with
/// the categories below them, the filters, and the freshness windows the in-stock filter needs.
/// </summary>
public sealed class SearchPlannerTests
{
    private static readonly Guid Electricals = Guid.Parse("00000000-0000-0000-0000-000000000101");
    private static readonly Guid Fans = Guid.Parse("00000000-0000-0000-0000-000000000102");
    private static readonly Guid CeilingFans = Guid.Parse("00000000-0000-0000-0000-000000000103");
    private static readonly Guid Medicines = Guid.Parse("00000000-0000-0000-0000-000000000104");

    private static readonly CategoryFreshness MedicineWindows =
        new(TimeSpan.FromDays(7), TimeSpan.FromHours(24), TimeSpan.FromDays(30));

    /// <summary>Electricals ⊃ Fans ⊃ Ceiling fans, and Medicines with a 24 h stock window.</summary>
    private static readonly QueryVocabulary Tree = new(TestVocabulary.Source with
    {
        Categories =
        [
            .. TestVocabulary.Source.Categories,
            Category(Electricals, "Electricals", null), Category(Fans, "Table and wall fans", Electricals),
            Category(CeilingFans, "Ceiling fans", Fans),
            Category(Medicines, "Medicines", null) with { Freshness = MedicineWindows }
        ]
    });

    [Fact]
    public void A_category_tree_is_the_category_then_everything_below_it()
    {
        Assert.Equal([Electricals, Fans, CeilingFans], Tree.CategoryTreeOf(Electricals));
        Assert.Equal([CeilingFans], Tree.CategoryTreeOf(CeilingFans));
        var unknown = Guid.CreateVersion7();
        Assert.Equal([unknown], Tree.CategoryTreeOf(unknown));
    }

    [Fact]
    public void A_keyword_is_searched_in_every_form_and_a_number_joined_to_its_unit_also_apart()
    {
        // ST-031 review: "1200mm" also finds "1200 mm"; the alternatives come from query understanding.
        Assert.Equal(["1200mm", "1200 mm"], SearchPlanner.FormsOf(new QueryKeyword("1200mm", [])));
        Assert.Equal(["1.5ton", "1.5 ton"], SearchPlanner.FormsOf(new QueryKeyword("1.5ton", [])));
        Assert.Equal(["toothbrush", "tooth brush"],
            SearchPlanner.FormsOf(new QueryKeyword("toothbrush", ["tooth brush", "toothbrush"])));
        Assert.Equal(["fan"], SearchPlanner.FormsOf(new QueryKeyword("fan", [])));
        Assert.Equal(["mm1200"], SearchPlanner.FormsOf(new QueryKeyword("mm1200", [])));
    }

    [Theory]
    [InlineData("plumber near whitfield")]
    [InlineData("plumber whitfield hatra")]
    public void An_offered_places_words_stay_keywords_but_its_marker_is_not_required(string raw)
    {
        // SRCH-03.2, ST-031 review: "near" or "hatra" as a required word would make every document miss.
        var interpretation = TestVocabulary.Interpret(raw);
        Assert.NotNull(interpretation.LocationSuggestion);

        var plan = SearchPlanner.PlanOf(interpretation, new SearchQuery { Q = raw }, Origin, TestVocabulary.Prepared,
            Now);

        Assert.Equal(["plumber", "whitfield"], plan.Keywords.Select(forms => forms[0]));
        Assert.Equal(["plumber", "whitfield"], plan.TypedKeywords);
    }

    [Fact]
    public void A_marker_word_with_no_offered_place_is_an_ordinary_keyword()
    {
        var interpretation = TestVocabulary.Interpret("plumber") with
        {
            Keywords = [new QueryKeyword("plumber", []), new QueryKeyword("near", [])]
        };

        var plan = SearchPlanner.PlanOf(interpretation, new SearchQuery { Q = "plumber near" }, Origin,
            TestVocabulary.Prepared, Now);

        Assert.Equal(["plumber", "near"], plan.Keywords.Select(forms => forms[0]));
    }

    [Fact]
    public void The_plan_carries_the_keywords_the_origin_and_the_filters()
    {
        var interpretation = TestVocabulary.Interpret("crompton 1200mm ceiling fan");
        var query = new SearchQuery { Q = interpretation.Raw, Filters = new SearchFilters { InStockOnly = true } };

        var plan = SearchPlanner.PlanOf(interpretation, query, Origin, TestVocabulary.Prepared, Now);

        Assert.Equal((Origin.Lat, Origin.Lon, Now), (plan.OriginLat, plan.OriginLon, plan.Now));
        Assert.Contains(plan.Keywords, forms => forms.SequenceEqual(["1200mm", "1200 mm"]));
        Assert.Equal(interpretation.Keywords.Select(keyword => keyword.Text), plan.TypedKeywords);
        Assert.Same(query.Filters, plan.Filters);
        Assert.Empty(plan.FilterCategoryIds);
        Assert.False(plan.IsBrowse);
        Assert.False(plan.IsPlaceBrowse);
        Assert.Equal(TimeSpan.FromHours(72), plan.DefaultStockWindow);
    }

    [Fact]
    public void A_brand_and_a_model_number_become_escaped_prefix_patterns()
    {
        // 07 SR-4, B-8: each key a LIKE prefix, its \, % and _ escaped (compaction leaves none; defence in depth).
        var interpretation = TestVocabulary.Interpret("havels hs-1200") with
        {
            ModelKeys = ["havells|hs1200|", @"a\b%c_d|"]
        };

        var plan = SearchPlanner.PlanOf(interpretation, new SearchQuery { Q = interpretation.Raw }, Origin,
            TestVocabulary.Prepared, Now);

        Assert.Equal(["havells|hs1200|%", @"a\\b\%c\_d|%"], plan.ModelPrefixes);
        Assert.True(plan.HasModelSearch);
        Assert.Equal(["havells|hs1200|", "havels|hs1200|"], TestVocabulary.Interpret("havels hs-1200").ModelKeys);
    }

    [Fact]
    public void Without_an_interpretation_or_offers_there_is_no_model_search()
    {
        var plan = SearchPlanner.PlanOf(null, new SearchQuery(), Origin, TestVocabulary.Prepared, Now);
        var withModel = plan with { ModelPrefixes = ["havells|hs1200|%"] };

        Assert.Empty(plan.ModelPrefixes);
        Assert.False(plan.HasModelSearch);
        Assert.False((withModel with { Filters = new SearchFilters { ResultKinds = [ResultKind.Provider] } })
            .HasModelSearch);
    }

    [Fact]
    public void A_query_category_brings_the_categories_below_it_at_its_confidence()
    {
        var interpretation = new QueryInterpretation
        {
            Raw = "electricals",
            Normalized = "electricals",
            Keywords = [],
            Intent = QueryIntent.Product,
            IntentConfidence = 1,
            Categories =
            [
                new InterpretedCategory(Electricals, CategoryKinds.Product, "electricals", 0.8),
                new InterpretedCategory(Fans, CategoryKinds.Product, "fans", 0.9)
            ]
        };

        var plan = SearchPlanner.PlanOf(interpretation, new SearchQuery(), Origin, Tree, Now);

        // Fans and Ceiling fans are in both trees: the better confidence counts.
        Assert.Equal([new PlannedCategory(Electricals, 0.8), new PlannedCategory(Fans, 0.9),
            new PlannedCategory(CeilingFans, 0.9)], plan.Categories);
        Assert.False(plan.IsBrowse);
    }

    [Fact]
    public void A_category_browse_filters_by_the_category_tree_and_matches_everything_in_it()
    {
        var query = new SearchQuery { Filters = new SearchFilters { CategoryId = Fans } };

        var plan = SearchPlanner.PlanOf(null, query, Origin, Tree, Now);

        Assert.Equal([Fans, CeilingFans], plan.FilterCategoryIds);
        Assert.Empty(plan.Keywords);
        Assert.Empty(plan.Categories);
        Assert.Empty(plan.TypedKeywords);
        Assert.True(plan.IsBrowse);
        // The category index finds its documents: the match probe, not the nearest-first one (07 SR-2, DEC-024).
        Assert.False(plan.IsPlaceBrowse);
    }

    [Theory]
    [InlineData("in whitefield")]
    [InlineData("whitefield")]
    public void A_query_of_only_a_place_matches_everything_and_takes_the_nearest_first_probe(string raw)
    {
        // SRCH-03.1: the place moves the origin and leaves nothing to match, so only the filters narrow the
        // documents and the nearest ones are read from the point index (07 SR-2, DEC-024).
        var interpretation = TestVocabulary.Interpret(raw);

        var plan = SearchPlanner.PlanOf(interpretation, new SearchQuery { Q = interpretation.Raw }, Origin,
            TestVocabulary.Prepared, Now);

        Assert.Empty(plan.Keywords);
        Assert.Empty(plan.Categories);
        Assert.Empty(plan.FilterCategoryIds);
        Assert.True(plan.IsBrowse);
        Assert.True(plan.IsPlaceBrowse);
    }

    [Fact]
    public void Only_stock_windows_that_differ_from_the_default_are_sent()
    {
        var plan = SearchPlanner.PlanOf(null, new SearchQuery(), Origin, Tree, Now);

        Assert.Equal(new Dictionary<Guid, TimeSpan> { [Medicines] = TimeSpan.FromHours(24) }, plan.StockWindows);
    }

    [Fact]
    public void Offers_and_branches_are_searched_unless_the_result_kinds_leave_them_out()
    {
        // (offers, branches): providers and potential sellers are both branch documents.
        Assert.Equal((true, true), DocumentsSearchedFor([]));
        Assert.Equal((true, false), DocumentsSearchedFor([ResultKind.ExactOffer]));
        Assert.Equal((false, true), DocumentsSearchedFor([ResultKind.Provider]));
        Assert.Equal((false, true), DocumentsSearchedFor([ResultKind.PotentialSeller]));
    }

    [Fact]
    public void Branches_are_not_searched_under_a_filter_only_an_offer_passes()
    {
        // 01 §3.5: a price and stock are an offer's (DEC-024: reading the branches such a filter rejects took 4 s).
        Assert.Equal((true, false), DocumentsSearchedFor(new SearchFilters { PriceTypes = ["QUOTE"] }));
        Assert.Equal((true, false), DocumentsSearchedFor(new SearchFilters { MinPrice = 100 }));
        Assert.Equal((true, false), DocumentsSearchedFor(new SearchFilters { MaxPrice = 100 }));
        Assert.Equal((true, false), DocumentsSearchedFor(new SearchFilters { InStockOnly = true }));
        Assert.Equal((true, true), DocumentsSearchedFor(new SearchFilters { MinRating = 4, VerifiedOnly = true }));
    }

    [Fact]
    public void A_product_search_is_a_product_intent_or_a_browse_of_a_product_category()
    {
        // 01 §3.3: only then does a branch matching by category become a potential seller.
        Assert.True(SearchPlanner.IsProductSearch(TestVocabulary.Interpret("ceiling fan"), new SearchQuery(), Tree));
        Assert.False(SearchPlanner.IsProductSearch(TestVocabulary.Interpret("plumber"), new SearchQuery(), Tree));
        Assert.True(SearchPlanner.IsProductSearch(null, Browse(Fans), Tree));
        Assert.False(SearchPlanner.IsProductSearch(null, Browse(TestVocabulary.Plumbing), Tree));
        Assert.False(SearchPlanner.IsProductSearch(null, Browse(Guid.CreateVersion7()), Tree));
        Assert.False(SearchPlanner.IsProductSearch(null, new SearchQuery(), Tree));
    }

    private static (bool IncludesOffers, bool IncludesBranches) DocumentsSearchedFor(IReadOnlyList<ResultKind> kinds) =>
        DocumentsSearchedFor(new SearchFilters { ResultKinds = kinds });

    private static (bool IncludesOffers, bool IncludesBranches) DocumentsSearchedFor(SearchFilters filters)
    {
        var plan = SearchPlanner.PlanOf(null, new SearchQuery { Filters = filters }, Origin, Tree, Now);
        return (plan.IncludesOffers, plan.IncludesBranches);
    }

    private static SearchQuery Browse(Guid categoryId) =>
        new() { Filters = new SearchFilters { CategoryId = categoryId } };

    private static VocabularyCategory Category(Guid id, string name, Guid? parentId) =>
        new(id, CategoryKinds.Product, name, null, [], parentId, TestVocabulary.DefaultFreshness);
}
