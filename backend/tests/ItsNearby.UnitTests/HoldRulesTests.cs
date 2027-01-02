using ItsNearby.Infrastructure;

namespace ItsNearby.UnitTests;

/// <summary>BUG-100 (design §6, DEC-132): when a shop's text waits for staff, and what ends that.</summary>
public sealed class HoldRulesTests
{
    private static readonly byte[] FirstText = [1];
    private static readonly byte[] OtherText = [2];
    private static readonly CheckedText NoText = new(null, []);

    [Fact]
    public void A_text_without_a_barred_word_is_shown() =>
        Assert.Equal(new HoldStep(false, false, false, false), HoldRules.StepFor(new(FirstText, []), null));

    [Fact]
    public void A_text_with_one_waits_for_staff() =>
        Assert.Equal(new HoldStep(true, false, true, false), HoldRules.StepFor(new(FirstText, ["beer"]), null));

    [Theory]
    [InlineData(HoldStates.Waiting, true)]
    [InlineData(HoldStates.Refused, true)]
    [InlineData(HoldStates.Cleared, false)]
    public void The_same_text_read_again_keeps_its_hold(string state, bool isHidden)
    {
        var step = HoldRules.StepFor(new(FirstText, ["beer"]), Hold(state, FirstText));

        Assert.Equal((isHidden, false, false), (step.IsHidden, step.EndsHold, step.OpensHold));
    }

    [Fact]
    public void An_allowed_text_waits_again_only_for_a_word_staff_have_not_seen_in_it()
    {
        var allowed = Hold(HoldStates.Cleared, FirstText);

        Assert.Equal(new HoldStep(true, true, true, false),
            HoldRules.StepFor(new(FirstText, ["beer", "rum"]), allowed));
        Assert.Equal(new HoldStep(false, false, false, false), HoldRules.StepFor(new(FirstText, []), allowed));
    }

    [Theory]
    [InlineData(HoldStates.Waiting)]
    [InlineData(HoldStates.Cleared)]
    public void A_changed_text_is_judged_anew(string state)
    {
        Assert.Equal(new HoldStep(false, true, false, false),
            HoldRules.StepFor(new(OtherText, []), Hold(state, FirstText)));
        Assert.Equal(new HoldStep(true, true, true, false),
            HoldRules.StepFor(new(OtherText, ["rum"]), Hold(state, FirstText)));
    }

    [Fact]
    public void After_a_refusal_the_next_text_waits_whatever_the_list_says() =>
        Assert.Equal(new HoldStep(true, true, true, true),
            HoldRules.StepFor(new(OtherText, []), Hold(HoldStates.Refused, FirstText)));

    [Fact]
    public void Another_change_while_it_waits_does_not_get_round_the_refusal() =>
        Assert.Equal(new HoldStep(true, true, true, true),
            HoldRules.StepFor(new(OtherText, []), Hold(HoldStates.Waiting, FirstText, isAfterRefusal: true)));

    [Fact]
    public void Emptying_the_text_first_does_not_get_round_the_refusal()
    {
        Assert.Equal(new HoldStep(false, true, false, true),
            HoldRules.StepFor(NoText, Hold(HoldStates.Refused, FirstText)));
        Assert.Equal(new HoldStep(true, false, true, true),
            HoldRules.StepFor(new(OtherText, []), Hold(HoldStates.Ended, FirstText, isAfterRefusal: true)));
    }

    [Fact]
    public void Once_staff_allow_a_text_the_refusal_before_it_no_longer_counts() =>
        Assert.Equal(new HoldStep(false, true, false, false),
            HoldRules.StepFor(new(OtherText, []), Hold(HoldStates.Cleared, FirstText, isAfterRefusal: true)));

    [Fact]
    public void A_place_without_a_text_has_nothing_to_hide() =>
        Assert.Equal(new HoldStep(false, false, false, false), HoldRules.StepFor(NoText, null));

    private static LatestHold Hold(string state, byte[] hash, bool isAfterRefusal = false) => new()
    {
        Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), Field = HeldTexts.Name, State = state, TextHash = hash,
        WordsFound = ["beer"], IsAfterRefusal = isAfterRefusal
    };
}
