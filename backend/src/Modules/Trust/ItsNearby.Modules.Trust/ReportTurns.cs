namespace ItsNearby.Modules.Trust;

/// <summary>
/// Where a case stands (ST-071 design §2). It is open while <see cref="Outcome"/> is null; it is the staff's from
/// <see cref="StaffFrom"/> on; the shop may answer while a round is open.
/// </summary>
internal sealed record ReportTurn(DateTimeOffset StaffFrom, DateTimeOffset StaffDueAt)
{
    public DateTimeOffset? ShopAskedAt { get; init; }
    public bool IsAskedByStaff { get; init; }
    public string? ShopAnswer { get; init; }
    public DateTimeOffset? ShopAnsweredAt { get; init; }
    public string? Outcome { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }

    public bool IsOpen => Outcome is null;

    /// <summary>The shop was asked and hasn't answered yet: it may, once.</summary>
    public bool IsRoundOpen => IsOpen && ShopAskedAt is not null && ShopAnswer is null;
}

/// <summary>
/// Whose turn a case is after each thing that can happen to it: the one place that decides it (design §2's table). An
/// answer never moves the staff's deadline back, and the shop's word closes a case only while nobody has a reason to
/// doubt it.
/// </summary>
internal sealed class ReportTurns(ReportOptions options)
{
    /// <summary>A first report: the shop is asked, unless only staff may see it or nobody can answer.</summary>
    public ReportTurn Start(string reason, bool canShopAnswer, DateTimeOffset now) =>
        !ReportReasons.IsStaffOnly(reason) && canShopAnswer
            ? AskShop(reason, isByStaff: false, now)
            : new ReportTurn(now, DueAfter(reason, now));

    /// <summary>A new round. What the shop said before is in the case's history.</summary>
    public ReportTurn AskShop(string reason, bool isByStaff, DateTimeOffset now)
    {
        var staffFrom = now.AddDays(options.ShopAnswersWithinDays);
        return new ReportTurn(staffFrom, DueAfter(reason, staffFrom)) { ShopAskedAt = now, IsAskedByStaff = isByStaff };
    }

    /// <summary>
    /// The shop answers its open round. In time, asked by us and not outweighed, its word closes the case. Otherwise
    /// the answer is written down for staff, who have the case from now, or since when they had it.
    /// </summary>
    public ReportTurn Answer(ReportTurn turn, string reason, string answer, int people, DateTimeOffset now)
    {
        var answered = turn with { ShopAnswer = answer, ShopAnsweredAt = now };
        var isInTime = now < turn.StaffFrom;
        var isOutweighed = answer == ReportAnswers.Right && people >= options.PeopleOutweighingShop;
        if (isInTime && !turn.IsAskedByStaff && !isOutweighed)
            return answered with
            {
                Outcome = answer == ReportAnswers.Fixed ? ReportOutcomes.ShopFixed : ReportOutcomes.ShopSaysRight,
                ClosedAt = now
            };
        return isInTime ? answered with { StaffFrom = now, StaffDueAt = DueAfter(reason, now) } : answered;
    }

    /// <summary>Whether a report made now is about the thing the shop said was settled.</summary>
    public bool CanReopen(ReportTurn turn, DateTimeOffset now) =>
        turn.ClosedAt is { } closedAt && ReportOutcomes.IsShops(turn.Outcome)
        && closedAt > now.AddDays(-options.ReopensWithinDays);

    /// <summary>
    /// Someone says it is still wrong. A new person, while few have said so: the shop is asked again. Someone who had
    /// said so before, or enough people: they dispute the shop's word, so it is the staff's, and the shop has no say.
    /// </summary>
    public ReportTurn Reopen(ReportTurn turn, string reason, ReopenedBy by, DateTimeOffset now) =>
        by.IsNewPerson && by.CanShopAnswer && by.People < options.PeopleOutweighingShop
            ? AskShop(reason, isByStaff: false, now)
            : turn with { Outcome = null, ClosedAt = null, StaffFrom = now, StaffDueAt = DueAfter(reason, now) };

    public static ReportTurn Close(ReportTurn turn, string outcome, DateTimeOffset now) =>
        turn with { Outcome = outcome, ClosedAt = now };

    private DateTimeOffset DueAfter(string reason, DateTimeOffset staffFrom) =>
        staffFrom.AddHours(reason == ReportReasons.Suspicious ? options.FraudWithinHours : options.OthersWithinHours);
}

/// <summary>Who opens a case again: how many people have said it, this one included.</summary>
internal sealed record ReopenedBy(bool IsNewPerson, int People, bool CanShopAnswer);
