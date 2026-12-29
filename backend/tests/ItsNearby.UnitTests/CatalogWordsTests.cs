using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>BUG-007 (DEC-110): which words the catalog knows, and which one a misspelt word was meant to be.</summary>
public sealed class CatalogWordsTests
{
    private static readonly CatalogWords Words = new(new SearchVocabulary(
    [
        CategoryOf("Carpentry", "ಮರಗೆಲಸ", ["carpenter", "wood work"], ["ladder"]),
        CategoryOf("Plywood & laminates", null, ["plywood shop", "plywood"], []),
        CategoryOf("Chicken & meat", null, ["chicken", "meet and greet"], []),
        CategoryOf("Refrigerators", null, ["refrigerator", "fridge"], []),
        CategoryOf("Tailors", null, ["tailor", "sailor suits"], []),
        CategoryOf("Mattresses", null, ["mattes", "matter", "matted"], [])
    ],
    [],
    [
        new VocabularySynonym("en", "crompton", ["Crompton Greaves"], SynonymKinds.Brand),
        new VocabularySynonym("en", "bakary", ["bakery"], SynonymKinds.Spelling),
        new VocabularySynonym("kn-Latn", "ripeari", ["repair"], SynonymKinds.Transliteration),
        new VocabularySynonym("en", "nearby", [], SynonymKinds.Filler),
        new VocabularySynonym("en", "rental", [], SynonymKinds.Rental),
        new VocabularySynonym("en", "showroom", [], SynonymKinds.Shop)
    ],
    TestVocabulary.DefaultFreshness));

    [Theory]
    [InlineData("carpentar", "carpenter")] // a letter changed
    [InlineData("plywod", "plywood")] // dropped
    [InlineData("chickenn", "chicken")] // added
    [InlineData("chikcen", "chicken")] // swapped with its neighbour
    [InlineData("refrijerater", "refrigerator")] // two edits in a long word
    [InlineData("cromptan", "crompton")] // a brand
    [InlineData("greavs", "greaves")] // what a synonym stands for
    [InlineData("bakeri", "bakery")]
    [InlineData("laddar", "ladder")] // rented out
    [InlineData("tailer", "tailor")]
    [InlineData("nearbyy", "nearby")] // the words around what is wanted are misspelt too
    [InlineData("rentel", "rental")]
    [InlineData("showrom", "showroom")]
    public void A_misspelt_word_is_corrected_to_the_catalogs(string typed, string meant)
    {
        Assert.Equal(meant, Words.CorrectionOf(typed));
    }

    [Theory]
    [InlineData("piano")] // nothing like it
    [InlineData("wodd")] // one edit from "wood", but too short
    [InlineData("meat")]
    [InlineData("plywde")] // two edits in a short word
    [InlineData("refrjertor")] // three in a long one
    [InlineData("bailor")] // another first letter
    [InlineData("bakarr")] // like "bakary", itself a misspelling, and two edits from "bakery"
    [InlineData("ripeark")]
    [InlineData("bakary")] // written so in the catalog
    [InlineData("tailors")] // one letter from "tailor", and a word of its own
    [InlineData("ಮರಗೆಲ")] // Kannada
    [InlineData("chicken2")]
    public void Any_other_word_is_left_alone(string typed)
    {
        Assert.Null(Words.CorrectionOf(typed));
    }

    [Theory]
    [InlineData("mattep", "matted")] // "matter" and "mattes" are as near: the alphabet's first
    [InlineData("meett", "meet")] // four letters are enough to correct to
    public void The_same_word_is_always_chosen(string typed, string meant)
    {
        Assert.Equal(meant, Words.CorrectionOf(typed));
    }

    [Fact]
    public void Of_equally_near_words_the_one_in_more_terms_is_chosen()
    {
        var words = new CatalogWords(new SearchVocabulary(
            [CategoryOf("Paint", null, ["paint shop", "point"], [])], [], [], TestVocabulary.DefaultFreshness));

        Assert.Equal("paint", words.CorrectionOf("pxint"));
    }

    [Theory]
    [InlineData("carpenter", true)]
    [InlineData("carpentter", true)] // it sounds the same
    [InlineData("ಮರಗೆಲಸ", true)]
    [InlineData("bakary", true)] // a known misspelling
    [InlineData("ladder", true)]
    [InlineData("lakshmi", false)]
    [InlineData("showroom", false)] // these name nothing to find
    [InlineData("nearby", false)]
    [InlineData("rental", false)]
    public void Knows_the_words_that_name_something(string word, bool isKnown)
    {
        Assert.Equal(isKnown, Words.Knows(word));
    }

    private static VocabularyCategory CategoryOf(
        string nameEn, string? nameKn, string[] aliases, string[] rentedItems) =>
        new(Guid.NewGuid(), CategoryKinds.Mixed, nameEn, nameKn,
            [.. aliases.Select(alias => new VocabularyAlias("en", alias))], null, TestVocabulary.DefaultFreshness)
        {
            RentedItems = [.. rentedItems.Select(item => new VocabularyRentedItem("en", item, IsHome: false))]
        };
}
