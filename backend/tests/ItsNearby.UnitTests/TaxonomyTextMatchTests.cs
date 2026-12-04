using ItsNearby.Modules.Taxonomy;

namespace ItsNearby.UnitTests;

/// <summary>
/// Search within categories (SCR-MC-12, 08 §1.4, DEC-010): normalisation, trigrams and match strength.
/// </summary>
public sealed class TaxonomyTextMatchTests
{
    private const double Threshold = 0.3;

    [Theory]
    [InlineData("  AC   Repair ", "ac repair")]
    [InlineData("ＡＣ　ｒｅｐａｉｒ", "ac repair")] // full-width letters and space (NFKC)
    [InlineData("ಕೊಳಾಯಿ", "ಕೊಳಾಯಿ")] // Kannada vowel signs are kept
    [InlineData("Home Décor", "home decor")] // Latin accents folded, as unaccent does
    [InlineData("ಫ್ಯಾನ್\u200Cಗಳು", "ಫ್ಯಾನ್ಗಳು")] // zero-width non-joiner dropped
    [InlineData("ಕ್\u200Dಷ", "ಕ್ಷ")] // zero-width joiner dropped
    public void Text_is_normalised_the_same_way_on_both_sides(string text, string expected)
    {
        Assert.Equal(expected, TextMatch.Normalize(text));
    }

    [Fact]
    public void Trigrams_pad_each_word_as_pg_trgm_does()
    {
        Assert.Equal(["  c", " ca", "cat", "at "], TextMatch.Trigrams("cat"));
    }

    [Fact]
    public void Punctuation_and_symbols_separate_words()
    {
        var trigrams = TextMatch.Trigrams("electrical & hardware");

        Assert.Contains("  h", trigrams);
        Assert.DoesNotContain(" & ", trigrams);
        Assert.Empty(TextMatch.Trigrams("&"));
    }

    [Fact]
    public void Similarity_is_shared_trigrams_over_all_trigrams()
    {
        var cat = TextMatch.Trigrams("cat");

        Assert.Equal(1, TextMatch.Similarity(cat, cat));
        Assert.Equal(0, TextMatch.Similarity(cat, TextMatch.Trigrams("dog")));
        Assert.Equal(0, TextMatch.Similarity(cat, new HashSet<string>()));
        Assert.Equal(0, TextMatch.Similarity(new HashSet<string>(), cat));
        // "cat" and "ca" share "  c" and " ca" of 5 distinct trigrams: 0.4, as pg_trgm's similarity('cat', 'ca').
        Assert.Equal(2.0 / 5, TextMatch.Similarity(cat, TextMatch.Trigrams("ca")));
    }

    [Theory]
    [InlineData("tap repair", "Tap repair", MatchStrength.Exact)]
    [InlineData("tap", "Tap repair", MatchStrength.WordPrefix)]
    [InlineData("rep", "Tap repair", MatchStrength.WordPrefix)] // a later word
    [InlineData("pair", "Tap repair", MatchStrength.Contains)]
    [InlineData("barathnatyam", "Bharatanatyam", MatchStrength.Similar)] // a common misspelling (08 §1.4)
    [InlineData("grocery", "Plumbing", MatchStrength.None)]
    public void Matches_are_graded_from_exact_to_none(string query, string text, MatchStrength expected)
    {
        var match = TextMatch.Compare(SearchableText.Of(query), SearchableText.Of(text), Threshold);

        Assert.Equal(expected, match.Strength);
    }

    [Fact]
    public void A_stronger_match_outranks_a_more_similar_weaker_one()
    {
        var weakButSimilar = new TextMatchResult(MatchStrength.Similar, 0.9);
        var strongerContains = new TextMatchResult(MatchStrength.Contains, 0.2);
        var closerContains = new TextMatchResult(MatchStrength.Contains, 0.5);

        Assert.True(strongerContains.CompareTo(weakButSimilar) > 0);
        Assert.True(closerContains.CompareTo(strongerContains) > 0);
    }
}
