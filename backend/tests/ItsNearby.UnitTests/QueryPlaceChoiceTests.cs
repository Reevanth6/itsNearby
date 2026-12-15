using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.TestVocabulary;

namespace ItsNearby.UnitTests;

/// <summary>
/// The visitor's choice about the place the words name (DEC-026 item 4; SRCH-03.1, SRCH-03.2): OFF keeps an applied
/// place from being the origin, and an offered place's id takes it, for the same words only.
/// </summary>
public sealed class QueryPlaceChoiceTests
{
    private static QueryInterpretation InterpretWith(string raw, QueryPlaceChoice choice) =>
        QueryInterpreter.Interpret(raw, Prepared, new SearchQueryOptions(), choice);

    [Fact]
    public void Off_keeps_an_applied_place_from_the_origin_and_its_words_from_the_keywords() // SRCH-03.1
    {
        var interpretation = InterpretWith("tap repair near Whitefield", QueryPlaceChoice.Off);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Equal("tap repair", interpretation.Normalized);
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal(PlaceChoiceEffect.TurnedOff, interpretation.PlaceChoice);
    }

    [Fact]
    public void Off_changes_nothing_for_a_place_only_offered()
    {
        var interpretation = InterpretWith("tap repair near whitfield", QueryPlaceChoice.Off);

        Assert.Null(interpretation.Location);
        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.Null(interpretation.PlaceChoice);
    }

    [Fact]
    public void The_offered_place_taken_is_applied_with_its_own_confidence() // SRCH-03.2
    {
        var interpretation = InterpretWith("tap repair near whitfield", QueryPlaceChoice.Offered(Whitefield));

        var location = interpretation.Location;
        Assert.NotNull(location);
        Assert.Equal(Whitefield, location.LocalityId);
        Assert.True(location.Confidence < new SearchQueryOptions().MinConfidence);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.False(interpretation.IsUncertain);
        Assert.Equal("tap repair", interpretation.Normalized); // the misspelt word and its marker are out
        Assert.Equal([Plumbing], CategoryIds(interpretation));
        Assert.Equal(PlaceChoiceEffect.OfferTaken, interpretation.PlaceChoice);
    }

    [Fact]
    public void An_id_other_than_the_one_offered_is_ignored()
    {
        var interpretation = InterpretWith("tap repair near whitfield", QueryPlaceChoice.Offered(Chickpet));

        Assert.Null(interpretation.Location);
        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.Equal("tap repair near whitfield", interpretation.Normalized);
        Assert.Null(interpretation.PlaceChoice);
    }

    [Fact]
    public void An_id_for_a_place_applied_already_changes_nothing()
    {
        var interpretation = InterpretWith("tap repair near Whitefield", QueryPlaceChoice.Offered(Whitefield));

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal(1.0, interpretation.Location?.Confidence);
        Assert.Null(interpretation.PlaceChoice);
    }

    [Fact]
    public void A_choice_with_no_place_in_the_words_changes_nothing()
    {
        var interpretation = InterpretWith("tap repair", QueryPlaceChoice.Off);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
        Assert.Null(interpretation.PlaceChoice);
    }

    [Theory]
    [InlineData(PlaceChoiceEffect.TurnedOff, "OFF")]
    [InlineData(PlaceChoiceEffect.OfferTaken, "OFFERED")]
    [InlineData(null, null)]
    public void The_interpretation_sample_names_only_a_choice_that_changed_the_place(
        PlaceChoiceEffect? effect, string? expected) // A-09: the thresholds are tuned from both
    {
        Assert.Equal(expected, QueryInterpretationLog.ChoiceNameOf(effect));
    }
}
