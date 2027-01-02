using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>What ST-083 shares with other code: barred words, links in a text, a business's slug.</summary>
public sealed class StarterTextTests
{
    [Theory]
    [InlineData("Asha WINES", true)]
    [InlineData("wine-shop", true)]
    [InlineData("ಆಶಾ ವೈನ್ಸ್", true)]
    [InlineData("ಆಶಾ ವೈ‌ನ್ಸ್", true)]
    [InlineData("ｗｉｎｅ", true)]
    [InlineData("Asha Winery", true)]
    [InlineData("W\u00EDne", true)] // an accent, in one character or beside it
    [InlineData("wi\u0301ne", true)]
    [InlineData("w\u0336ine", true)]
    [InlineData("Wine2", true)] // a digit beside it
    [InlineData("Barber and Barista", false)]
    [InlineData("B4r", false)]
    [InlineData("ಬಾರ್ಬರ್", false)] // "barber" begins with the letters of "bar"
    [InlineData("", false)]
    public void A_barred_word_counts_as_a_whole_word_in_any_case(string text, bool isBarred) =>
        Assert.Equal(isBarred, BarredWords.IsIn(text));

    [Fact]
    public void A_text_is_read_as_words_with_their_digits_or_without_them()
    {
        const string text = "Asha\u2122 24x7, 2nd Café";

        Assert.Equal(["asha", "24x7", "2nd", "cafe"], BarredWords.WordsOf(text));
        Assert.Equal(["asha", "x", "nd", "cafe"], BarredWords.LetterWordsOf(text));
    }

    [Fact]
    public void A_reader_can_add_words_of_its_own()
    {
        Assert.True(BarredWords.IsIn("Asha Clinic", new HashSet<string> { "clinic" }));
        Assert.False(BarredWords.IsIn("Asha Clinic"));
    }

    [Theory]
    [InlineData("https://asha", true)]
    [InlineData("WWW.asha", true)]
    [InlineData("asha.in", true)]
    [InlineData("t.me/asha", true)]
    [InlineData("tel:98", true)]
    [InlineData("No.1 Rs.20", false)]
    public void A_link_is_found_in_a_text(string text, bool isLink) => Assert.Equal(isLink, LinkText.HasLink(text));

    [Fact]
    public void A_slug_is_the_name_in_ASCII_and_the_end_of_the_id()
    {
        var id = Guid.Parse("0194c040-0000-7000-8000-0000abcd1234");

        Assert.Equal("asha-s-bakery-2-abcd1234", BusinessSlugs.Of("  Asha's Bakery & 2!", id));
        Assert.Equal("business-abcd1234", BusinessSlugs.Of("ಆಶಾ", id));
        Assert.Equal($"{new string('a', 59)}-abcd1234", BusinessSlugs.Of($"{new string('a', 59)} bcd", id));
    }
}
