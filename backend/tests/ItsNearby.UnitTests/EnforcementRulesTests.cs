using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-081 slice 2 (design §4, OPS-01.3): a reason from the action's list, and a note that says why.</summary>
public sealed class EnforcementRulesTests
{
    [Theory]
    [InlineData(null, "Fake licence sent in.", "reasonCode")]
    [InlineData("fraud", "Fake licence sent in.", "reasonCode")]
    [InlineData("RESOLVED", "Fake licence sent in.", "reasonCode")]
    [InlineData("FRAUD", null, "note")]
    [InlineData("FRAUD", "   long enough   ", null)]
    [InlineData("FRAUD", "  short   ", "note")]
    [InlineData("FRAUD", "Fake licence sent in.", null)]
    public void A_suspension_needs_its_reason_and_a_note(string? reasonCode, string? note, string? field)
    {
        var problem = EnforcementRules.ProblemOf(new EnforcementRequest(reasonCode, note),
            EnforcementRules.SuspendReasons);

        Assert.Equal(field, problem?.Errors?[0].Field);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(1000, true)]
    [InlineData(9, false)]
    [InlineData(1001, false)]
    public void The_note_is_10_to_1000_characters(int length, bool isAccepted) =>
        Assert.Equal(isAccepted, EnforcementRules.ProblemOf(
            new EnforcementRequest("MISTAKE", new string('a', length)), EnforcementRules.ReinstateReasons) is null);
}
