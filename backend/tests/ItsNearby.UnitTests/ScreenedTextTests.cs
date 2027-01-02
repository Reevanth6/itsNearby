using System.Security.Cryptography;
using System.Text;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-100 (design §4): which words of a shop's text wait for staff. A name, a description and a label are read with
/// the whole list, an item and an address with fewer words.
/// </summary>
public sealed class ScreenedTextTests
{
    [Theory]
    [InlineData("Fresh bread and cakes every morning")]
    [InlineData("Ramesh Barber Shop")]
    [InlineData("Ginger and garlic paste")]
    [InlineData("The heroine's saree")]
    [InlineData("")]
    [InlineData("24 x 7, 500 ml, 1 2 3")]
    public void An_ordinary_text_has_no_barred_word(string text) =>
        Assert.Empty(ScreenedText.WordsFoundIn(text, TextScope.General));

    [Theory]
    [InlineData("Old Monk Rum 750 ml", "rum")]
    [InlineData("WHISKY & more", "whisky")]
    [InlineData("Ganesh bidi, gutkha", "bidi", "gutkha")]
    [InlineData("Pan Masala", "pan masala")]
    [InlineData("Instant personal loan", "loan")]
    [InlineData("Chilled beer. Beer!", "beer")]
    public void The_goods_we_never_list_are_found_once_each(string text, params string[] words) =>
        Assert.Equal(words, ScreenedText.WordsFoundIn(text, TextScope.Item));

    [Theory]
    [InlineData("b33r")]
    [InlineData("b e e r")]
    [InlineData("b.e.e.r")]
    [InlineData("B 3 3 R")]
    [InlineData("bееr")] // the Cyrillic letter that looks like an e
    [InlineData("bεer")] // the Greek one
    [InlineData("béer")]
    [InlineData("be‍er")]
    [InlineData("beer2")]
    [InlineData("ｂｅｅｒ")] // full-width letters
    public void A_word_is_found_however_it_is_spelled(string text) =>
        Assert.Equal(["beer"], ScreenedText.WordsFoundIn(text, TextScope.General));

    [Theory]
    [InlineData("ಬಿಯರ್")]
    [InlineData("ಬಿಯರ್‌ಗಳು")]
    [InlineData("ಬಿಯರ್ಗಳ ಅಂಗಡಿ")]
    public void A_Kannada_word_is_found_with_its_endings(string text) =>
        Assert.Equal(["ಬಿಯರ್"], ScreenedText.WordsFoundIn(text, TextScope.General));

    [Theory]
    [InlineData("ಬಾರ್ಬರ್ ಶಾಪ್")] // barber
    [InlineData("ಮದ್ಯಾಹ್ನ ಊಟ")] // the afternoon, as it is often written
    [InlineData("ರಮ್ಯ ಸ್ಟೋರ್ಸ್")] // a person's name
    public void A_Kannada_word_that_only_starts_alike_is_not_found(string text) =>
        Assert.Empty(ScreenedText.WordsFoundIn(text, TextScope.General));

    [Theory]
    [InlineData("Dove soap bar")]
    [InlineData("Clay matka 10 litres")]
    [InlineData("Cream cracker biscuits")]
    [InlineData("Hot glue gun")]
    [InlineData("Ford Escort brake pads")]
    [InlineData("Wine glass, set of 6")]
    [InlineData("Beer mug")]
    [InlineData("Plum and rum cake")]
    [InlineData("Car cigarette lighter")]
    [InlineData("Water pistol")]
    public void An_item_with_an_innocent_use_of_a_word_is_not_held(string title) =>
        Assert.Empty(ScreenedText.WordsFoundIn(title, TextScope.Item));

    [Theory]
    [InlineData("Satta matka tips", "satta", "matka")]
    [InlineData("Diwali crackers box", "crackers")]
    [InlineData("Air gun .177", "gun")]
    [InlineData("Escort services", "escort")]
    [InlineData("Wine glass with wine", "wine")]
    public void An_item_is_held_when_the_word_beside_it_tells_what_is_meant(string title, params string[] words) =>
        Assert.Equal(words, ScreenedText.WordsFoundIn(title, TextScope.Item));

    [Fact]
    public void A_name_is_held_for_a_word_that_an_item_may_have() =>
        Assert.Equal(["bar"], ScreenedText.WordsFoundIn("Sri Sai Bar", TextScope.General));

    [Theory]
    [InlineData("Next to Sri Sai Wines, opposite Blue Moon Bar")]
    [InlineData("ಮದ್ಯದ ಅಂಗಡಿ ಪಕ್ಕ")]
    public void An_address_may_name_the_place_it_is_beside(string address) =>
        Assert.Empty(ScreenedText.WordsFoundIn(address, TextScope.Address));

    [Fact]
    public void Two_words_that_are_barred_together_are_found_in_every_scope() =>
        Assert.All(Enum.GetValues<TextScope>(), scope =>
            Assert.Equal(["pan masala"], ScreenedText.WordsFoundIn("Pan masala", scope)));

    [Fact]
    public void An_address_is_no_place_to_offer_the_goods() =>
        Assert.Equal(["whisky", "gutkha"],
            ScreenedText.WordsFoundIn("Whisky and gutkha here, 1st Main", TextScope.Address));

    /// <summary>
    /// A newer version makes the job read every stored text again (design §6), so a changed list must raise it. When
    /// this fails: raise <see cref="ScreenedText.Version"/>, then put the new hash here.
    /// </summary>
    [Fact]
    public void The_version_goes_up_with_each_change_of_the_lists()
    {
        var lists = string.Join('\n', ScreenedText.Lists.Order(StringComparer.Ordinal));
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lists)));
        var actual = $"{ScreenedText.Version} {hash}";
        Assert.True(actual == "1 0c2ee1961c0833a92166d09ba89a85b3e8acd6cd4c1af4f599cc3cc116580377", actual);
    }
}
