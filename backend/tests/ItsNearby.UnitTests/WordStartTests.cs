using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>BUG-085: the pattern that tells a word's beginning from its middle (07 SD-5).</summary>
public sealed class WordStartTests
{
    [Theory]
    [InlineData("cement", @"\mcement")]
    [InlineData("ಸಿಮೆಂಟ್", @"\mಸಿಮೆಂಟ್")] // its vowel signs are marks, not letters
    [InlineData("1200", "")] // may be a part of a model number
    [InlineData("hs-1200", "")]
    [InlineData("a.c", "")] // nothing that means something in a pattern gets into one
    public void Only_a_word_of_letters_has_a_pattern(string typed, string pattern) =>
        Assert.Equal(pattern, SearchSql.WordStart(typed));
}
