using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Why one member of staff can't decide a case that others can: an appeal goes to someone other than who made the
/// decision (PROV-03.2, OPS-01.4), and a link and its decision take two people (security ST-052 S-11). One rule for
/// reading a case, taking it and deciding it, so that no page offers what the decision refuses (BUG-040).
/// </summary>
public static class DecisionBars
{
    public const string DecidedBefore = "DECIDED_BEFORE";
    public const string Linked = "LINKED";

    public static string? Of(Guid staffId, string queue, Guid? decidedBy, Guid? linkedBy)
    {
        if (queue == CaseQueues.Appeal && decidedBy == staffId) return DecidedBefore;
        return linkedBy == staffId ? Linked : null;
    }

    /// <summary>The refusal for a bar; null for none.</summary>
    public static Error? ErrorOf(string? bar) => bar switch
    {
        null => null,
        DecidedBefore => DecisionErrors.SameReviewer,
        _ => DecisionErrors.SameLinker
    };
}
