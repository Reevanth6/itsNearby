using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-091 (design Docs/design/BUG-007-second-look.md §3.4): "products" and "items" say that things are wanted, not
/// which, so a second look leaves them out, unless the query names a category.
/// </summary>
public sealed class GeneralWordsTests
{
    [Theory]
    [InlineData("Personal care PRODUCTS", "personal care")]
    [InlineData("personal care products", "personal care")] // the catalog has "products", in "cleaning products"
    [InlineData("personal care product", "personal care")] // never corrected to it
    [InlineData("personal care prodcts", "personal care products", "personal care")]
    [InlineData("personal care products shop", "personal care shop")]
    [InlineData("cleaning products")] // a category's name keeps its word: "cleaning" is a service
    [InlineData("best cleaning products", "cleaning products")]
    [InlineData("best plumber products", "plumber products")] // whatever category it is
    [InlineData("zubaida products")] // "products" alone is no search
    [InlineData("products items")]
    public void A_general_word_is_left_out_unless_a_category_is_named(string query, params string[] tries)
    {
        Assert.Equal(tries, QueryInterpreter.Interpret(query, WithGeneralWords, new SearchQueryOptions())
            .SecondLookTexts);
    }

    [Theory]
    [InlineData("toor dal products", "toor dal")]
    [InlineData("toor items", "toor")]
    public void The_listings_are_asked_about_the_other_words(string query, string asked)
    {
        var question = QueryInterpreter.Interpret(query, WithGeneralWords, new SearchQueryOptions())
            .ListedWordsQuestion!;

        Assert.Equal(asked, string.Join(' ', question.AskedWords));
        Assert.Equal(asked, question.TextWith(asked.Split(' ').ToHashSet()));
    }

    /// <summary>"Products" in one category's alias, and a category that a query names only in part.</summary>
    private static QueryVocabulary WithGeneralWords { get; } = new(Source with
    {
        Categories =
        [
            .. Source.Categories,
            new VocabularyCategory(Guid.CreateVersion7(), CategoryKinds.Product, "Household & cleaning supplies", null,
                [new VocabularyAlias("en", "cleaning products")], null, DefaultFreshness),
            new VocabularyCategory(Guid.CreateVersion7(), CategoryKinds.Product, "Personal care & toiletries", null,
                [], null, DefaultFreshness)
        ]
    });
}
