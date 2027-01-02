using System.Text.Json;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-012, BUG-011, BUG-009, BUG-007 (DEC-110) on the migrated catalog, through the API: a search that asks for a shop
/// finds shops by what they sell and lists them first, and a search that found nothing is answered with corrected or
/// fewer words, and says so.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ShopSearchTests(PostgresFixture database) : SearchApiTestBase(database)
{
    [Theory]
    [InlineData("grocery shop")]
    [InlineData("grocery stores near me")]
    [InlineData("grocery angadi")]
    public async Task A_shop_that_says_shop_nowhere_is_found_and_comes_before_what_farther_ones_sell(string query)
    {
        var shop = BranchAt(1, "Sri Lakshmi Grocery", Kirana);
        var offers = new[] { OfferAt(3, "Grocery hamper", Kirana), OfferAt(4, "Grocery basket", Kirana) };
        await SeedAsync(offers, [shop]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near(query));

        Assert.Equal([shop.Id, .. offers.Select(offer => offer.Id)], IdsOf(page));
        Assert.Equal(["PROVIDER", "EXACT_OFFER", "EXACT_OFFER"], KindsOf(page));
        Assert.Null(SearchedForOf(page));
    }

    [Fact]
    public async Task The_shops_come_before_a_business_that_has_none()
    {
        // BUG-012's own query: an electrician for the whole city came before the electrical shops nearby.
        var visiting = Visiting(BranchAt(1, "Urban Electrical", Kirana));
        var shop = BranchAt(4, "Balaji Works", Kirana) with { Description = "electrical" };
        var offer = OfferAt(2, "Electrical tape", Kirana);
        await SeedAsync([offer], [visiting, shop]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near("electrical shop"));

        Assert.Equal([shop.Id, visiting.Id, offer.Id], IdsOf(page));
        Assert.Equal(["PROVIDER", "PROVIDER", "EXACT_OFFER"], KindsOf(page));
    }

    [Theory]
    [InlineData("carpentar", "carpenter")] // misspelt
    [InlineData("carpentar shop", "carpenter shop")]
    [InlineData("carpenter cheapest", "carpenter")] // a word no document has
    [InlineData("best carpenter shop near me", "carpenter shop")]
    public async Task A_search_that_found_nothing_is_answered_with_other_words_and_says_so(string query, string shown)
    {
        // Not in its title: the similar-title match (DEC-025) finds "carpentar" there without a second look.
        await SeedAsync([], [BranchAt(2, "Ravi Works", Kirana) with { Description = "carpenter for doors" }]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near(query));

        Assert.Single(ResultsOf(page));
        Assert.Equal((shown, query), (SearchedForOf(page), page.GetProperty("query").GetProperty("raw").GetString()));
    }

    [Theory] // BUG-084: "toor" and "dal" are in no category, brand or synonym, but shops list them.
    [InlineData("toor dal bestest", "toor dal")]
    [InlineData("bestest TOOR dal 2 kg", "toor dal")] // "2" and "kg" are no reason to find anything
    [InlineData("toor dal in whitefield bestest", "toor dal")]
    [InlineData("toor dal bestest shop", "toor dal")] // it still asks for shops, though the words shown don't say so
    public async Task Words_only_the_listings_know_are_searched_without_the_ones_nobody_knows(string query, string shown)
    {
        var whitefield = await WhitefieldCentreAsync();
        var near = OfferAt(2, "Toor dal, 1 kg", Kirana);
        await SeedAsync([near, OfferAt(2, "Toor dal, 5 kg", Kirana) with { PublicPoint = whitefield }], []);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near(query));

        Assert.NotEmpty(ResultsOf(page));
        Assert.Equal(shown, SearchedForOf(page));
    }

    [Theory]
    [InlineData("zubaida bestest")] // no listing has either
    [InlineData("zubaida 2 kg")] // listings have "kg", which names nothing
    [InlineData("delivered bestest")] // only a description has it, not the name of what is sold
    [InlineData("expired bestest")] // the only offer named so is over
    [InlineData("branchname bestest")] // a shop's name is not a thing for sale
    [InlineData("toor basmati")] // both are sold, but not together: nothing found is the truth
    public async Task Nothing_stays_the_answer_when_no_listed_thing_is_left(string query)
    {
        await SeedAsync(
            [
                OfferAt(2, "Dal, 1 kg", Kirana) with { Description = "delivered" },
                OfferAt(2, "Toor lentils", Kirana), OfferAt(2, "Basmati", Kirana),
                OfferAt(2, "Expired hamper", Kirana) with { ValidUntil = DateTimeOffset.UtcNow.AddDays(-1) }
            ],
            [BranchAt(2, "Branchname Works", Kirana)]);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near(query));

        Assert.Empty(ResultsOf(page));
        Assert.Null(SearchedForOf(page));
    }

    [Theory] // An offer the search could never list says nothing of its words (ADR-14: a search stays in its city).
    [InlineData(120, "")] // in another city
    [InlineData(8, "&radiusKm=5")] // outside the distance that was asked for
    public async Task A_word_only_an_offer_out_of_reach_is_named_with_is_left_out(double kilometres, string distance)
    {
        await SeedAsync([OfferAt(2, "Toor dal, 1 kg", Kirana), OfferAt(kilometres, "Bestest hamper", Kirana)], []);
        await using var factory = Api();

        var page = await SearchAsync(factory.CreateClient(), Near("toor dal bestest", distance));

        Assert.Single(ResultsOf(page));
        Assert.Equal("toor dal", SearchedForOf(page));
    }

    [Fact]
    public async Task A_name_with_its_shop_word_is_searched_whole_first_and_then_without_it()
    {
        // Not filed under Kirana, whose own name, "Kirana & general store", is in its documents' text.
        await SeedAsync([],
        [
            BranchAt(1, "Ravi Works", Plumbing) with { Description = "Zubeda and sons" },
            BranchAt(2, "Yakshini Store", Plumbing),
            BranchAt(3, "Asha Works", Plumbing) with { Description = "Yakshini and sons" }
        ]);
        await using var factory = Api();
        using var client = factory.CreateClient();

        var whole = await SearchAsync(client, Near("yakshini store"));
        var cut = await SearchAsync(client, Near("zubeda store"));

        Assert.Equal((1, null), (ResultsOf(whole).Count, SearchedForOf(whole)));
        Assert.Equal((1, "zubeda"), (ResultsOf(cut).Count, SearchedForOf(cut)));
    }

    [Fact]
    public async Task The_next_pages_are_of_the_words_searched_for()
    {
        await SeedAsync([], [.. Enumerable.Range(1, 5).Select(km =>
            BranchAt(km, "Ravi Works", Kirana) with { Description = "carpenter" })]);
        await using var factory = Api();
        using var client = factory.CreateClient();

        var first = await SearchAsync(client, Near("carpentar", "&limit=3"));
        var cursor = Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!);
        var second = await SearchAsync(client, Near("carpentar", $"&limit=3&cursor={cursor}"));

        Assert.Equal("carpenter", SearchedForOf(second));
        Assert.Equal(5, IdsOf(first).Concat(IdsOf(second)).Distinct().Count());
    }

    [Fact]
    public async Task What_was_typed_is_counted_as_a_search_that_found_nothing()
    {
        await SeedAsync([], [BranchAt(2, "Ravi Works", Kirana) with { Description = "carpenter" }]);
        await ExecuteAsync("DELETE FROM search.zero_result_searches WHERE normalized_query LIKE 'carpent%'");
        await using var factory = Api();

        await SearchAsync(factory.CreateClient(), Near("carpentre"));

        Assert.Equal(["carpentre"], await QueryAsync<string>(
            "SELECT normalized_query FROM search.zero_result_searches WHERE normalized_query LIKE 'carpent%'"));
    }

    [Fact]
    public async Task Every_shop_word_is_stored_as_queries_are_normalised_and_kannadas_still_always_leaves()
    {
        // They match by exact text only, so a row written another way would never match.
        await using var factory = Api();
        var synonyms = (await factory.Services.GetRequiredService<ISearchVocabularySource>()
            .GetAsync(CancellationToken.None)).Synonyms;
        var shopWords = synonyms.Where(synonym => synonym.Kind == SynonymKinds.Shop).ToList();

        Assert.Equal(
            ["angadi", "dealer", "dealers", "shop", "shops", "showroom", "showrooms", "store", "stores", "ಅಂಗಡಿ"],
            shopWords.Select(synonym => synonym.Term).Order(StringComparer.Ordinal));
        Assert.All(shopWords, synonym => Assert.Equal(QueryText.Normalize(synonym.Term), synonym.Term));
        Assert.Equal(["angadi", "ಅಂಗಡಿ"], synonyms.Where(synonym => synonym.Kind == SynonymKinds.Filler)
            .Select(synonym => synonym.Term).Intersect(shopWords.Select(synonym => synonym.Term))
            .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_words_of_categories_that_name_nothing_are_only_these()
    {
        // They are compared by sound, so a new filler, rental or shop word may hide a category's own word: it would
        // then be in this list, and searches would leave that word out.
        await using var factory = Api();
        var vocabulary = await factory.Services.GetRequiredService<ISearchVocabularySource>()
            .GetAsync(CancellationToken.None);
        var words = new CatalogWords(vocabulary);

        var hidden = vocabulary.Categories
            .SelectMany(category => category.Aliases.Select(alias => alias.Text)
                .Concat([category.NameEn, category.NameKn ?? ""]))
            .SelectMany(term => QueryText.Normalize(term).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(words.IsCommon).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(
            ["and", "angadi", "at", "dealer", "for", "hire", "on", "rent", "rental", "rentals", "shop", "shops",
                "showroom", "store", "stores", "ಅಂಗಡಿ"],
            hidden);
    }

    [Fact] // BUG-091
    public async Task A_general_word_is_never_all_that_a_category_is_called()
    {
        // A second look leaves these words out. A category called only "Things" would then be lost to it.
        await using var factory = Api();
        var vocabulary = await factory.Services.GetRequiredService<ISearchVocabularySource>()
            .GetAsync(CancellationToken.None);
        var words = new CatalogWords(vocabulary);

        var withGeneralWord = vocabulary.Categories
            .SelectMany(category => category.Aliases.Select(alias => alias.Text).Append(category.NameEn))
            .Select(term => QueryText.Normalize(term).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(term => term.Any(CatalogWords.IsGeneral)).ToList();

        Assert.Contains(withGeneralWord, term => term is ["cleaning", "products"]);
        Assert.All(withGeneralWord, term =>
            Assert.Contains(term, word => !CatalogWords.IsGeneral(word) && words.Knows(word)));
    }

    private static string? SearchedForOf(JsonElement page) =>
        page.GetProperty("query").TryGetProperty("searchedFor", out var words) ? words.GetString() : null;
}
