namespace ItsNearby.Modules.Provider;

/// <summary>
/// What staff wrote to the claimant with their last decision (PROV-03.1, UX-AD-03): one rule for the claim's page and
/// for the list that says whether the page has a message (BUG-045). It shows while that decision stands, so not once
/// the person has answered or appealed. Each part reads the alias <c>claim</c>.
/// </summary>
internal static class ClaimMessages
{
    /// <summary>
    /// With an approval, a rejection or an upheld appeal. An upheld appeal puts the claim back IN_REVIEW, where a reply
    /// to a request for information leaves it too, still with the request's note: the reason tells the two apart. Reads
    /// <c>@upheldReasons</c>, UPHOLD's of <see cref="Decisions.ReasonCodes"/>.
    /// </summary>
    public const string DecisionNoteSql = """
        CASE WHEN claim.status IN ('APPROVED', 'REJECTED')
                  OR (claim.status = 'IN_REVIEW' AND claim.decision_reason_code = ANY(@upheldReasons))
             THEN claim.decision_note END
        """;

    /// <summary>With a request for information that waits for its answer.</summary>
    public const string InfoRequestedSql = """
        CASE WHEN claim.status = 'INFO_REQUESTED' THEN claim.decision_note END
        """;

    /// <summary>True while the claim's page shows either of the two.</summary>
    public const string HasMessageSql = $"(coalesce({DecisionNoteSql}, {InfoRequestedSql}) IS NOT NULL)";

    /// <summary>
    /// Whether the note that is kept asked for information, whatever has happened since: only a decision writes the
    /// reason, always with its note. Null without a decision. Reads <c>@questionReasons</c>, REQUEST_INFO's.
    /// </summary>
    public const string IsQuestionSql = "(claim.decision_reason_code = ANY(@questionReasons))";

    /// <summary>The value of <c>@upheldReasons</c>.</summary>
    public static string[] UpheldReasons() => [.. Decisions.ReasonCodes[Decisions.Uphold]];

    /// <summary>The value of <c>@questionReasons</c>.</summary>
    public static string[] QuestionReasons() => [.. Decisions.ReasonCodes[Decisions.RequestInfo]];
}
