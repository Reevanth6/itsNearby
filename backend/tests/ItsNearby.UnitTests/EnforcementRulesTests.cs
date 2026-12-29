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

    [Theory]
    [InlineData(true, "OPERATOR_CONFIRMED", "KNOWN_CONTACT")]
    [InlineData(true, "OPERATOR_CONFIRMED", "KNOWN_CONTACT", "CLAIM_EVIDENCE")]
    [InlineData(false)]
    [InlineData(false, "KNOWN_CONTACT")]
    [InlineData(false, "KNOWN_CONTACT", "KNOWN_CONTACT")]
    [InlineData(false, "KNOWN_CONTACT", "CLAIM_EVIDENCE", "CODE_SENT")]
    public void An_owner_is_confirmed_by_two_different_proofs_we_know(bool isAccepted, params string[] proofs) =>
        Assert.Equal(isAccepted ? null : "proofs", ProblemFieldOf("OWNER_CONFIRMED", proofs));

    [Fact]
    public void Proofs_are_missing_when_none_are_sent_and_go_with_no_other_reason()
    {
        Assert.Equal("proofs", ProblemFieldOf("OWNER_CONFIRMED", null));
        Assert.Equal("proofs", ProblemFieldOf("MISTAKE", ["KNOWN_CONTACT", "CLAIM_EVIDENCE"]));
        Assert.Null(ProblemFieldOf("MISTAKE", []));
        Assert.Equal("reasonCode", EnforcementRules.ProblemOf(new EnforcementRequest("OWNER_CONFIRMED",
            "Lifting a suspension has no such reason."), EnforcementRules.ReinstateReasons)?.Errors?[0].Field);
    }

    [Theory]
    [InlineData("ACCOUNT_COMPROMISED", "OWNER_CONFIRMED", true)]
    [InlineData("ACCOUNT_COMPROMISED", "MISTAKE", true)]
    [InlineData("ACCOUNT_COMPROMISED", "RESOLVED", false)]
    [InlineData("ACCOUNT_COMPROMISED", "OTHER", false)]
    [InlineData("FRAUD", "RESOLVED", true)]
    [InlineData(null, "OTHER", true)]
    public void A_stolen_account_opens_for_its_owner_or_a_mistaken_lock(string? locked, string unlock, bool opens) =>
        Assert.Equal(opens, EnforcementRules.Opens(locked, unlock));

    private static string? ProblemFieldOf(string reasonCode, string[]? proofs) => EnforcementRules.ProblemOf(
        new EnforcementRequest(reasonCode, "The phone company wrote back.", proofs),
        EnforcementRules.UnlockReasons)?.Errors?[0].Field;
}
