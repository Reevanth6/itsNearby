using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-031: vocabulary terms matched by normalised text, by sound key, and by the trigram similarity of sound keys
/// (a misspelling), each term once at its strongest match.
/// </summary>
public sealed class TermIndexTests
{
    private const double MinSimilarity = 0.5;
    private const int MinSimilarKeyLength = 4;

    private static readonly TermIndex<string> Index = new(
    [
        ("whitefield", "Whitefield"), ("ವೈಟ್ಫೀಲ್ಡ್", "Whitefield (kn)"), ("nalli repair", "Tap repair"),
        ("nali repair", "Tap repair (variant)"), ("", "Nothing")
    ]);

    [Fact]
    public void The_same_text_is_an_exact_match_and_its_sound_twins_are_sound_matches()
    {
        var matches = Index.Match("nalli repair", MinSimilarity, MinSimilarKeyLength);

        Assert.Equal(
            [
                new TermMatch<string>("Tap repair", "nalli repair", TermMatchStrength.Exact, 1),
                new TermMatch<string>("Tap repair (variant)", "nali repair", TermMatchStrength.Sound, 1)
            ],
            matches);
    }

    [Fact]
    public void Kannada_and_its_latin_spelling_match_by_sound()
    {
        var matches = Index.Match("vaitfild", MinSimilarity, MinSimilarKeyLength);

        Assert.Equal(["Whitefield (kn)"], matches.Where(match => match.Strength == TermMatchStrength.Sound)
            .Select(match => match.Payload));
    }

    [Fact]
    public void A_misspelling_matches_with_the_similarity_of_the_keys()
    {
        var match = Assert.Single(Index.Match("whitfield", MinSimilarity, MinSimilarKeyLength));

        Assert.Equal("Whitefield", match.Payload);
        Assert.Equal(TermMatchStrength.Similar, match.Strength);
        Assert.Equal(8.0 / 13, match.Similarity, 6); // 8 shared trigrams of 10 and 11
    }

    [Fact]
    public void A_misspelling_below_the_similarity_threshold_or_with_a_short_key_does_not_match()
    {
        Assert.Empty(Index.Match("whitfield", minSimilarity: 0.7, MinSimilarKeyLength));
        Assert.Empty(Index.Match("whitfield", MinSimilarity, minSimilarKeyLength: 10));
    }

    [Fact]
    public void Exact_or_sound_matching_never_guesses_a_misspelling()
    {
        Assert.Empty(Index.MatchExactOrSound("whitfield"));
        Assert.Equal(["Whitefield"], Index.MatchExactOrSound("Whitefield".ToLowerInvariant())
            .Select(match => match.Payload));
    }

    [Fact]
    public void An_empty_term_is_not_indexed()
    {
        Assert.Empty(Index.Match("", MinSimilarity, minSimilarKeyLength: 0));
    }

    [Fact]
    public void Trigrams_are_pg_trgm_trigrams()
    {
        Assert.True(Trigrams.Of("ab  c").SetEquals(["  a", " ab", "ab ", "  c", " c "]));
    }
}
