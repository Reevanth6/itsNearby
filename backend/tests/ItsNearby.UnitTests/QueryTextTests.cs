using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// 01 §3.2 steps 2 and 3 (ST-031): a raw query made comparable with the indexed text, then split into words with
/// their scripts.
/// </summary>
public sealed class QueryTextTests
{
    private const char ZeroWidthNonJoiner = (char)0x200C;
    private const char PrivateUseCharacter = (char)0xE000;
    private const char UnassignedCharacter = (char)0x0378;

    [Theory]
    [InlineData("  Tap   REPAIR ", "tap repair")] // lower case, single spaces
    [InlineData("Café", "cafe")] // Latin accents dropped, as unaccent does
    [InlineData("ＦＡＮ", "fan")] // NFKC: full-width letters
    [InlineData("fan 🔥 ✓", "fan")] // emoji and symbols
    [InlineData("tap\trepair\u0000", "tap repair")] // control characters are spaces
    [InlineData("fan, light. (cheap)!", "fan light cheap")] // punctuation
    [InlineData("-fan- /a/ .5.", "fan a 5")] // - . / only between word characters
    [InlineData("hs-1200 2/3 1.5", "hs-1200 2/3 1.5")] // model numbers keep them (01 §3.2 step 2)
    [InlineData("Mixer/Grinder a/c wi-fi", "mixer grinder a c wi fi")] // words without a digit split there
    [InlineData("men's 'fan'", "mens fan")] // apostrophes inside a word dropped, elsewhere a break
    [InlineData("men’s wear", "mens wear")] // the typographic apostrophe too
    [InlineData("1200 mm fan", "1200mm fan")] // a number joined to its unit
    [InlineData("1.5 Ton AC", "1.5ton ac")]
    [InlineData("೧೨೦೦ mm", "1200mm")] // Kannada digits as ASCII digits
    [InlineData("2 in 1", "2 in 1")] // "in" is not a unit
    [InlineData("mm fan 1200", "mm fan 1200")] // a unit with no number before it, a number with no unit after
    [InlineData("", "")]
    public void Normalize_makes_a_query_comparable_with_indexed_text(string raw, string expected)
    {
        Assert.Equal(expected, QueryText.Normalize(raw));
    }

    [Fact]
    public void Normalize_removes_zero_width_joiners_private_use_and_unassigned_characters()
    {
        // Kannada keyboards type ZWNJ inconsistently ("ವೈಟ್ಫೀಲ್ಡ್" with or without it is one word).
        var typed = $"ವೈಟ್{ZeroWidthNonJoiner}ಫೀಲ್ಡ್ {PrivateUseCharacter}fan{UnassignedCharacter}";

        Assert.Equal("ವೈಟ್ಫೀಲ್ಡ್ fan", QueryText.Normalize(typed));
    }

    [Fact]
    public void Normalize_keeps_kannada_vowel_signs_and_viramas()
    {
        Assert.Equal("ನಲ್ಲಿ ರಿಪೇರಿ", QueryText.Normalize("ನಲ್ಲಿ  ರಿಪೇರಿ"));
    }

    [Fact]
    public void Tokenize_gives_each_word_its_script()
    {
        var tokens = QueryText.Tokenize("ನಲ್ಲಿ repair 1200mm 1.5 ನಲ್ಲಿx");

        Assert.Equal(
            [
                new QueryToken("ನಲ್ಲಿ", TokenScript.Kannada), new QueryToken("repair", TokenScript.Latin),
                new QueryToken("1200mm", TokenScript.Alphanumeric), new QueryToken("1.5", TokenScript.Number),
                new QueryToken("ನಲ್ಲಿx", TokenScript.Mixed)
            ],
            tokens);
    }

    [Theory]
    [InlineData("repair", TokenScript.Latin)]
    [InlineData("REPAIR", TokenScript.Latin)]
    [InlineData("straße", TokenScript.Latin)] // Latin letters without an accent to drop
    [InlineData("søren", TokenScript.Latin)]
    [InlineData("नल", TokenScript.Other)] // Devanagari is not Latin
    [InlineData("நல்", TokenScript.Other)] // nor is Tamil
    [InlineData("नल1", TokenScript.Other)]
    [InlineData("2×3", TokenScript.Number)] // × sits among the Latin letters but is not one
    public void ScriptOf_tells_latin_letters_from_other_scripts(string word, TokenScript script)
    {
        Assert.Equal(script, QueryText.ScriptOf(word));
    }

    [Fact]
    public void Tokenize_of_nothing_is_no_words()
    {
        Assert.Empty(QueryText.Tokenize(""));
    }

    [Theory]
    [InlineData('ಕ', true)]
    [InlineData('ಽ', true)] // the block, not only letters
    [InlineData('a', false)]
    [InlineData('१', false)] // Devanagari
    public void IsKannada_is_the_kannada_block(char character, bool expected)
    {
        Assert.Equal(expected, QueryText.IsKannada(character));
    }

    [Theory]
    [InlineData("9w", true)]
    [InlineData("1200mm", true)]
    [InlineData("1.5ton", true)]
    [InlineData("32gb", true)]
    [InlineData("150ah", false)]  // "ah" isn't a unit
    [InlineData("hs1200", false)] // letters first: a model
    [InlineData("1200", false)]   // no unit
    [InlineData("mm", false)]     // no number
    [InlineData("a1200mm", false)]
    public void A_measure_is_a_number_followed_by_a_unit(string word, bool isMeasure)
    {
        // ST-060 design §23.14 item 4 (R2-2): a measure is never a model number.
        Assert.Equal(isMeasure, QueryText.IsMeasure(word));
    }
}
