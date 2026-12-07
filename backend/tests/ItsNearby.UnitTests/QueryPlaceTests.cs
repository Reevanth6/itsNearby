using ItsNearby.Modules.Search;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// A place in the query (ST-031; 01 §3.2 step 5; SRCH-03.1, SRCH-03.2): found in the gazetteer with or without a
/// marker, in either script, applied as the origin or only offered, and told apart from places sharing its name.
/// </summary>
public sealed class QueryPlaceTests
{
    [Fact]
    public void A_place_with_a_marker_is_the_origin_and_leaves_the_keywords() // SRCH-03.1
    {
        var interpretation = Interpret("tap repair near Whitefield");

        var location = interpretation.Location;
        Assert.NotNull(location);
        Assert.Equal((Whitefield, "Whitefield", 12.9698, 77.75, "whitefield", 1.0),
            (location.LocalityId, location.NameEn, location.Lat, location.Lon, location.MatchedText,
                location.Confidence));
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal("tap repair", interpretation.Normalized);
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal("en", interpretation.DetectedLocale);
    }

    [Theory]
    [InlineData("plumber Whitefield alli", "kn-Latn")] // a marker after, in Latin letters
    [InlineData("plumber in whitefield", "en")]
    [InlineData("plumber at whitefield", "en")]
    [InlineData("plumber around whitefield", "en")]
    [InlineData("plumber whitefield hatra", "kn-Latn")]
    public void Markers_before_and_after_a_place_are_taken_with_it(string query, string locale)
    {
        var interpretation = Interpret(query);

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal(1, interpretation.Location?.Confidence);
        Assert.Equal("plumber", interpretation.Normalized);
        Assert.Equal(locale, interpretation.DetectedLocale);
    }

    [Fact]
    public void A_kannada_place_and_kannada_marker_are_found() // SRCH-03.1
    {
        // Typed with the zero-width non-joiner Kannada keyboards add.
        var interpretation = Interpret($"ವೈಟ್{(char)0x200C}ಫೀಲ್ಡ್ ಹತ್ತಿರ ಕೊಳಾಯಿ");

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal("ಕೊಳಾಯಿ", interpretation.Normalized);
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal("kn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_kannada_locative_suffix_marks_a_place()
    {
        var interpretation = Interpret("ಕೋರಮಂಗಲದಲ್ಲಿ ಕೊಳಾಯಿ");

        Assert.Equal(Koramangala, interpretation.Location?.LocalityId);
        Assert.Equal("ಕೋರಮಂಗಲ", interpretation.Location?.MatchedText);
        Assert.Equal(1, interpretation.Location?.Confidence);
        Assert.Equal("ಕೊಳಾಯಿ", interpretation.Normalized);
    }

    [Fact]
    public void A_place_typed_in_latin_letters_matches_its_kannada_name()
    {
        var interpretation = Interpret("near chikkapete");

        Assert.Equal(Chickpet, interpretation.Location?.LocalityId);
        Assert.Equal(0.9, interpretation.Location?.Confidence);
        Assert.Equal("kn-Latn", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_place_without_a_marker_is_less_sure_but_still_applied()
    {
        var interpretation = Interpret("plumber whitefield");

        Assert.Equal(0.8, interpretation.Location?.Confidence);
        Assert.Equal("plumber", interpretation.Normalized);
    }

    [Fact]
    public void A_place_below_the_threshold_is_offered_and_its_words_stay_keywords() // SRCH-03.1, SRCH-03.2
    {
        var strict = new SearchQueryOptions { MinConfidence = 0.9, MinSuggestionConfidence = 0.5 };

        var interpretation = Interpret("plumber whitefield", strict);

        Assert.Null(interpretation.Location);
        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal(0.8, interpretation.LocationSuggestion?.Confidence);
        Assert.Equal("plumber whitefield", interpretation.Normalized);
        Assert.True(interpretation.IsUncertain);
    }

    [Fact]
    public void A_place_just_below_the_threshold_is_offered_not_applied() // SRCH-03.1
    {
        // Decided on the exact score: rounded to two places, 0.6999 would read as 0.70 and become the origin.
        var options = new SearchQueryOptions { UnmarkedPlaceFactor = 0.6999 };

        var interpretation = Interpret("plumber whitefield", options);

        Assert.Null(interpretation.Location);
        var suggestion = interpretation.LocationSuggestion;
        Assert.NotNull(suggestion);
        Assert.Equal((Whitefield, 0.6999), (suggestion.LocalityId, suggestion.Confidence));
    }

    [Fact]
    public void A_place_below_the_suggestion_threshold_is_neither_applied_nor_offered()
    {
        var strict = new SearchQueryOptions { MinConfidence = 0.9, MinSuggestionConfidence = 0.85 };

        var interpretation = Interpret("plumber whitefield", strict);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal("plumber whitefield", interpretation.Normalized);
        Assert.Equal("en", interpretation.DetectedLocale);
    }

    [Fact]
    public void A_misspelt_place_is_offered()
    {
        var interpretation = Interpret("near whitfield");

        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.NotNull(interpretation.LocationSuggestion);
        Assert.Equal(0.52, interpretation.LocationSuggestion.Confidence, 2); // 8/13 similar keys × 0.85
        Assert.Equal("near whitfield", interpretation.Normalized);
    }

    [Fact]
    public void A_place_whose_name_is_also_a_category_is_only_offered()
    {
        var interpretation = Interpret("sarees in chickpet");

        Assert.Null(interpretation.Location);
        Assert.Equal(Chickpet, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal(0.5, interpretation.LocationSuggestion?.Confidence);
        Assert.Equal([Sarees], CategoryIds(interpretation));
    }

    [Fact]
    public void The_longest_place_name_wins_a_tie()
    {
        var interpretation = Interpret("near hsr layout");

        Assert.Equal(HsrLayout, interpretation.Location?.LocalityId);
        Assert.Equal("hsr layout", interpretation.Location?.MatchedText);
        Assert.Empty(interpretation.Keywords);
        Assert.Equal("", interpretation.Normalized);
    }

    [Theory]
    [InlineData("near kannalli", "00000000-0000-0000-0000-0000000000a5")] // the same kind: the smaller id
    [InlineData("near indiranagar", "00000000-0000-0000-0000-0000000000a8")] // the priority neighbourhood
    [InlineData("near hebbal", "00000000-0000-0000-0000-0000000000aa")] // the broader kind
    [InlineData("near kr puram", "00000000-0000-0000-0000-0000000000b2")] // the English name
    public void A_name_several_places_share_picks_one_as_locality_search_does_and_is_less_sure(
        string query, string expectedId) // DEC-014
    {
        var interpretation = Interpret(query);

        Assert.Equal(Guid.Parse(expectedId), interpretation.Location?.LocalityId);
        Assert.Equal(0.9, interpretation.Location?.Confidence);
    }
}
