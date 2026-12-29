using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// BUG-040 (PROV-03.2, OPS-01.4; security ST-052 S-11): who can't decide a case that others can, and why.
/// </summary>
public sealed class DecisionBarsTests
{
    private static readonly Guid Staff = Guid.CreateVersion7();
    private static readonly Guid Colleague = Guid.CreateVersion7();

    [Fact]
    public void Who_made_the_decision_under_appeal_is_barred_in_the_appeal_queue_alone()
    {
        Assert.Equal(DecisionBars.DecidedBefore, DecisionBars.Of(Staff, CaseQueues.Appeal, Staff, null));
        Assert.Null(DecisionBars.Of(Staff, CaseQueues.Appeal, Colleague, null));
        Assert.Null(DecisionBars.Of(Staff, CaseQueues.Appeal, null, null));
        Assert.Null(DecisionBars.Of(Staff, CaseQueues.Standard, Staff, null));
    }

    [Fact]
    public void Who_linked_the_claim_is_barred_in_any_queue_and_the_appeal_comes_first()
    {
        Assert.Equal(DecisionBars.Linked, DecisionBars.Of(Staff, CaseQueues.HighRisk, null, Staff));
        Assert.Null(DecisionBars.Of(Staff, CaseQueues.HighRisk, null, Colleague));
        Assert.Equal(DecisionBars.DecidedBefore, DecisionBars.Of(Staff, CaseQueues.Appeal, Staff, Staff));
    }

    [Fact]
    public void Each_bar_is_refused_in_its_own_words()
    {
        Assert.Null(DecisionBars.ErrorOf(null));
        Assert.Same(DecisionErrors.SameReviewer, DecisionBars.ErrorOf(DecisionBars.DecidedBefore));
        Assert.Same(DecisionErrors.SameLinker, DecisionBars.ErrorOf(DecisionBars.Linked));
    }
}
