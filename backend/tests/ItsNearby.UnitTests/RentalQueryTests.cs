using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-113 (RENT-09, RENT-10; design Docs/design/ST-113-rental-search.md §3 and §4): what a query with a rental word
/// asks for. The same on the migrated catalog: <c>RentalQuerySeedTests</c>.
/// </summary>
public sealed class RentalQueryTests
{
    private static readonly Guid SelfDrive = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Furniture = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid FurnitureRental = new("00000000-0000-0000-0000-000000000003");
    private static readonly Guid SofaRental = new("00000000-0000-0000-0000-000000000004");
    private static readonly Guid Pg = new("00000000-0000-0000-0000-000000000005");
    private static readonly Guid GuestHouses = new("00000000-0000-0000-0000-000000000006");
    private static readonly Guid Drivers = new("00000000-0000-0000-0000-000000000007");
    private static readonly Guid Notary = new("00000000-0000-0000-0000-000000000009");

    private static readonly QueryVocabulary Vocabulary = new(new SearchVocabulary(
        [
            Category(SelfDrive, "Self-drive rentals", items: ["bike", "car", "scooter"]),
            Category(Furniture, "Furniture", aliases: ["sofa"], kind: CategoryKinds.Product),
            Category(FurnitureRental, "Furniture rental", items: ["sofa", "washing machine", "machine"]),
            Category(SofaRental, "Sofa rental", parent: FurnitureRental),
            Category(Pg, "PG & hostels", aliases: ["pg"], items: ["house", "room"], isHome: true),
            Category(GuestHouses, "Service apartments", aliases: ["guest house"], items: ["house"], isHome: true),
            Category(Drivers, "Personal drivers", aliases: ["driver"]),
            Category(Notary, "Notary", items: ["agreement"])
        ],
        [],
        [
            .. new[] { "rent", "on rent", "for rent", "rent a", "hire", "on hire" }.Select(word =>
                new VocabularySynonym("en", word, [], SynonymKinds.Rental)),
            new VocabularySynonym("en", "near me", [], SynonymKinds.Filler)
        ],
        TestVocabulary.DefaultFreshness));

    private static VocabularyCategory Category(Guid id, string name, string[]? aliases = null, string[]? items = null,
        bool isHome = false, Guid? parent = null, string kind = CategoryKinds.Service) =>
        new(id, kind, name, null, [.. (aliases ?? []).Select(alias => new VocabularyAlias("en", alias))], parent,
            TestVocabulary.DefaultFreshness)
        {
            RentedItems = [.. (items ?? []).Select(item => new VocabularyRentedItem("en", item, isHome))]
        };

    private static QueryInterpretation Read(string query) =>
        QueryInterpreter.Interpret(query, Vocabulary, new SearchQueryOptions());

    private static Guid[] CategoriesOf(string query) => TestVocabulary.CategoryIds(Read(query));

    private static string KeywordsOf(string query) =>
        string.Join(' ', Read(query).Keywords.Select(keyword => keyword.Text));

    [Fact]
    public void A_misspelt_item_on_rent_is_still_asked_for_on_rent_in_a_second_look() // DEC-110
    {
        var typed = Read("scoter on rent");
        var text = Assert.Single(typed.SecondLookTexts);
        var again = QueryInterpreter.InterpretAgain(text, Vocabulary, new SearchQueryOptions());

        Assert.Equal("scooter on rent", text);
        Assert.Equal([SelfDrive], TestVocabulary.CategoryIds(again));
        Assert.Equal(new RentalQuery(IsHome: false), again.Rental);
        Assert.Empty(Read("bike on rent").SecondLookTexts);
        Assert.Equal(["bike on rent"], Read("cheapest bike on rent").SecondLookTexts);
    }

    [Theory]
    [InlineData("bike on rent", "bike")]
    [InlineData("bike for rent", "bike")]
    [InlineData("Bike Rent", "bike")]
    [InlineData("rent a bike", "bike")]
    [InlineData("bike on hire near me", "bike")]
    [InlineData("royal enfield bike on rent", "royal enfield bike")]
    [InlineData("rent royal enfield bike", "royal enfield bike")] // the item isn't beside the rental word
    [InlineData("bikes on rent", "bikes")] // by sound
    public void Any_way_to_say_on_rent_finds_who_rents_the_item_out(string query, string keywords) // RENT-10
    {
        var read = Read(query);

        Assert.Equal([SelfDrive], TestVocabulary.CategoryIds(read));
        Assert.Equal(new RentalQuery(IsHome: false), read.Rental);
        Assert.Equal(keywords, KeywordsOf(query));
        Assert.Equal(QueryIntent.Service, read.Intent);
        Assert.False(read.IsUncertain);
    }

    [Fact]
    public void Renting_a_thing_isnt_buying_it()
    {
        Assert.Equal([Furniture], CategoriesOf("sofa"));
        Assert.Null(Read("sofa").Rental);
        Assert.Equal([FurnitureRental], CategoriesOf("sofa on rent"));
    }

    [Fact]
    public void A_home_is_found_as_a_business_and_said_to_be_a_home() // RENT-09, 08 §5 Q5
    {
        var read = Read("house on rent");

        Assert.Equal([Pg, GuestHouses], TestVocabulary.CategoryIds(read));
        Assert.Equal(new RentalQuery(IsHome: true), read.Rental);
    }

    [Theory] // The item the rental words belong to
    [InlineData("house rent agreement", "Notary")] // right after them
    [InlineData("car bike sofa on rent", "Furniture rental")] // else the nearest before them
    [InlineData("rent my car or sofa", "Self-drive rentals")] // else the first later on
    [InlineData("washing machine on rent", "Furniture rental")] // all its words, not the last alone
    public void One_item_is_read(string query, string category)
    {
        var id = Assert.Single(CategoriesOf(query));

        Assert.Equal(category, Vocabulary.CategoriesById[id].NameEn);
        if (query.StartsWith("washing", StringComparison.Ordinal))
            Assert.Equal("washing machine", Read(query).Categories[0].MatchedText);
    }

    [Theory] // A category named nearer to the rental words, or by more words, is what is meant
    [InlineData("driver on hire", "Personal drivers")]
    [InlineData("car driver on hire", "Personal drivers")]
    [InlineData("guest house on rent", "Service apartments")]
    [InlineData("pg on rent", "PG & hostels")]
    public void A_category_named_with_a_rental_word_is_found_as_before(string query, string category)
    {
        var read = Read(query);

        Assert.Equal(category, Vocabulary.CategoriesById[Assert.Single(read.Categories).Id].NameEn);
        Assert.Null(read.Rental);
        Assert.Equal(query, KeywordsOf(query)); // nothing is left out of the words searched
    }

    [Fact]
    public void A_farther_category_doesnt_take_the_items_place()
    {
        Assert.Equal([Pg, GuestHouses], CategoriesOf("driver room house on rent"));
        Assert.Equal([SelfDrive], CategoriesOf("driver car on rent"));
    }

    [Theory]
    [InlineData("personl drivrs on rent")] // resembles Personal drivers
    [InlineData("drone on rent")]
    [InlineData("on rent")]
    public void With_a_rental_word_no_category_is_guessed_at(string query)
    {
        var read = Read(query);

        Assert.Empty(read.Categories);
        Assert.Null(read.CategorySuggestion);
        Assert.Null(read.Rental);
        Assert.Equal(query, KeywordsOf(query));
    }

    [Fact]
    public void Without_a_rental_word_a_misspelt_category_is_still_offered() =>
        Assert.Equal(Drivers, Read("personl drivrs").CategorySuggestion?.Id);

    [Fact]
    public void A_misspelt_item_is_offered_never_applied() // SRCH-03.2
    {
        var read = Read("scoter bike on rent");
        var misspelt = Read("washing machin on rent");

        Assert.Equal([SelfDrive], TestVocabulary.CategoryIds(read)); // the nearest that is sure
        Assert.Empty(misspelt.Categories);
        Assert.Equal(FurnitureRental, misspelt.CategorySuggestion?.Id);
        Assert.Null(misspelt.Rental);
        Assert.Equal("washing machin on rent", KeywordsOf("washing machin on rent"));
    }

    [Theory]
    [InlineData("bike rant")]
    [InlineData("bike hair")]
    public void A_word_that_only_sounds_like_a_rental_word_isnt_one(string query) => Assert.Null(Read(query).Rental);

    [Fact]
    public void What_was_asked_is_kept_whole_for_the_reports()
    {
        // The zero-result report must say what people can't find: "bike on rent", not "bike".
        Assert.Equal("royal enfield bike on rent", Read("Royal Enfield bike on rent near me").Normalized);
    }

    [Fact]
    public void Only_who_rents_the_item_out_is_searched()
    {
        // "bike" also names every bike mechanic. A category under one that rents counts too.
        Assert.Equal([SelfDrive], PlanOf("bike on rent").FilterCategoryIds);
        Assert.Equal([FurnitureRental, SofaRental], PlanOf("sofa on rent").FilterCategoryIds);
        Assert.Equal([["bike"]], PlanOf("bike on rent").Keywords);
        Assert.Empty(PlanOf("sofa").FilterCategoryIds);
        Assert.Empty(PlanOf("driver on hire").FilterCategoryIds);
        Assert.Equal([Drivers], PlanOf("bike on rent", Drivers).FilterCategoryIds); // the visitor's own choice
    }

    private static SearchPlan PlanOf(string query, Guid? categoryId = null)
    {
        var search = new SearchQuery { Q = query, Filters = new SearchFilters { CategoryId = categoryId } };
        return SearchPlanner.PlanOf(Read(query), search, new SearchPoint(12.97, 77.59), Vocabulary,
            DateTimeOffset.UnixEpoch);
    }
}
