using ItsNearby.Modules.Trust;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-071 (design §2, DEC-093): whose turn a report case is after each thing that can happen to it. The shop is asked
/// first and has three days; a possible fraud is the staff's alone; and no answer ever puts the staff off.
/// </summary>
public sealed class ReportTurnsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 6, 0, 0, TimeSpan.Zero);
    private static readonly ReportTurns Turns = new(new ReportOptions());

    private static ReportTurn Asked(DateTimeOffset? at = null, bool isByStaff = false) =>
        Turns.AskShop("WRONG_PHONE", isByStaff, at ?? Now);

    private static ReportTurn Answered(string answer, int people, DateTimeOffset at) =>
        Turns.Answer(Asked(), "WRONG_PHONE", answer, people, at);

    [Fact]
    public void An_ordinary_mistake_goes_to_the_shop_and_is_the_staffs_in_three_days()
    {
        var turn = Turns.Start("WRONG_PHONE", canShopAnswer: true, Now);

        Assert.True(turn.IsRoundOpen);
        Assert.Equal((Now, Now.AddDays(3), Now.AddDays(3).AddHours(72)),
            (turn.ShopAskedAt, turn.StaffFrom, turn.StaffDueAt));
        Assert.False(turn.IsAskedByStaff);
    }

    [Theory]
    [InlineData("SUSPICIOUS_BEHAVIOR", true, 24)] // DEC-093 item 2: the shop is never told
    [InlineData("OTHER", true, 72)] // only the text says what it is about, and the shop never sees it
    [InlineData("WRONG_PHONE", false, 72)] // nobody manages the shop
    public void What_the_shop_isnt_asked_is_the_staffs_at_once(string reason, bool canShopAnswer, int hours)
    {
        var turn = Turns.Start(reason, canShopAnswer, Now);

        Assert.True(turn.IsOpen);
        Assert.False(turn.IsRoundOpen);
        Assert.Null(turn.ShopAskedAt);
        Assert.Equal((Now, Now.AddHours(hours)), (turn.StaffFrom, turn.StaffDueAt));
    }

    [Theory]
    [InlineData("FIXED", 1, "SHOP_FIXED")]
    [InlineData("FIXED", 9, "SHOP_FIXED")] // many people said so, and the shop agrees with them
    [InlineData("RIGHT", 2, "SHOP_SAYS_RIGHT")]
    public void The_shops_word_closes_a_case_while_few_doubt_it(string answer, int people, string outcome)
    {
        var turn = Answered(answer, people, Now.AddDays(1));

        Assert.Equal((outcome, Now.AddDays(1), answer), (turn.Outcome, turn.ClosedAt, turn.ShopAnswer));
    }

    [Fact]
    public void Three_people_outweigh_the_shops_word_and_staff_have_it_from_then()
    {
        var turn = Answered("RIGHT", people: 3, Now.AddDays(1));

        Assert.True(turn.IsOpen);
        Assert.Equal((Now.AddDays(1), Now.AddDays(4)), (turn.StaffFrom, turn.StaffDueAt));
        Assert.False(turn.IsRoundOpen); // it answers once: a second answer could only put the staff off
    }

    [Theory]
    [InlineData("FIXED")]
    [InlineData("RIGHT")]
    public void A_late_answer_is_written_down_and_moves_nothing(string answer)
    {
        var asked = Asked();

        var turn = Turns.Answer(asked, "WRONG_PHONE", answer, people: 1, Now.AddDays(5));

        Assert.True(turn.IsOpen);
        Assert.Equal((asked.StaffFrom, asked.StaffDueAt, answer), (turn.StaffFrom, turn.StaffDueAt, turn.ShopAnswer));
    }

    [Fact]
    public void The_moment_the_three_days_end_an_answer_is_late()
    {
        Assert.False(Answered("FIXED", people: 1, Now.AddDays(3).AddTicks(-1)).IsOpen);
        Assert.True(Answered("FIXED", people: 1, Now.AddDays(3)).IsOpen);
    }

    [Theory]
    [InlineData("FIXED")]
    [InlineData("RIGHT")]
    public void An_answer_to_the_staffs_own_question_comes_back_to_them_at_once(string answer)
    {
        var turn = Turns.Answer(Asked(isByStaff: true), "WRONG_PHONE", answer, people: 1, Now.AddHours(2));

        Assert.True(turn.IsOpen);
        Assert.Equal((Now.AddHours(2), Now.AddHours(74)), (turn.StaffFrom, turn.StaffDueAt));
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void A_case_the_shop_closed_can_open_again_for_thirty_days(int daysLater, bool canReopen)
    {
        var closed = Answered("FIXED", people: 1, Now);

        Assert.Equal(canReopen, Turns.CanReopen(closed, Now.AddDays(daysLater)));
    }

    [Fact]
    public void A_case_staff_closed_and_an_open_one_dont_open_again()
    {
        Assert.False(Turns.CanReopen(ReportTurns.Close(Asked(), "NOTHING_WRONG", Now), Now));
        Assert.False(Turns.CanReopen(Asked(), Now));
    }

    [Fact]
    public void Someone_new_asks_the_shop_again_while_few_have_said_so()
    {
        var turn = Turns.Reopen(Answered("RIGHT", 1, Now), "WRONG_PHONE", new ReopenedBy(true, 2, true),
            Now.AddDays(1));

        Assert.True(turn.IsRoundOpen);
        Assert.Equal((Now.AddDays(1), Now.AddDays(4), null), (turn.ShopAskedAt, turn.StaffFrom, turn.ShopAnswer));
    }

    [Theory]
    [InlineData(false, 1, true)] // the person a false "I have fixed it" would have silenced
    [InlineData(true, 3, true)] // enough people
    [InlineData(true, 2, false)] // nobody manages the shop any more
    public void Whoever_disputes_the_shops_word_takes_it_to_staff_and_the_shop_has_no_say(bool isNewPerson, int people,
        bool canShopAnswer)
    {
        var turn = Turns.Reopen(Answered("FIXED", 1, Now), "WRONG_PHONE",
            new ReopenedBy(isNewPerson, people, canShopAnswer), Now.AddDays(1));

        Assert.True(turn.IsOpen);
        Assert.False(turn.IsRoundOpen);
        Assert.Null(turn.ClosedAt);
        Assert.Equal((Now.AddDays(1), "FIXED"), (turn.StaffFrom, turn.ShopAnswer));
    }

    [Theory]
    [InlineData(nameof(ReportOptions.PerDevicePerDay))]
    [InlineData(nameof(ReportOptions.PeopleForSeriousReport))]
    [InlineData(nameof(ReportOptions.ClosedCasesKeptDays))]
    public void A_rule_of_nought_stops_the_start(string name)
    {
        var options = new ReportOptions();
        typeof(ReportOptions).GetProperty(name)!.SetValue(options, 0);

        Assert.Contains(name, Assert.Throws<InvalidOperationException>(options.EnsureValid).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_keys_must_outlive_the_days_a_case_can_open_again()
    {
        new ReportOptions { KeysKeptDays = 33 }.EnsureValid();

        Assert.Throws<InvalidOperationException>(new ReportOptions { KeysKeptDays = 32 }.EnsureValid);
    }
}

/// <summary>ST-071 (design §1; 02 SCR-MC-11): what a report's body must hold.</summary>
public sealed class ReportValidationTests
{
    private static readonly Guid Branch = Guid.NewGuid();

    private static string? ProblemOf(string? reason, string? details = null, bool isOffer = false) =>
        ReportValidation.Check(new ReportRequest(Branch, isOffer ? Guid.NewGuid() : null, reason, details)).Error
            ?.Message;

    [Theory]
    [InlineData("WRONG_PHONE", false)]
    [InlineData("WRONG_LOCATION", false)]
    [InlineData("WRONG_COVERAGE", false)]
    [InlineData("WRONG_HOURS", false)]
    [InlineData("PERMANENTLY_CLOSED", false)]
    [InlineData("WRONG_PRICE", true)]
    [InlineData("WRONG_STOCK", true)]
    public void Each_reason_fits_a_shop_or_an_item_and_needs_no_text(string reason, bool isOffer)
    {
        Assert.Null(ProblemOf(reason, isOffer: isOffer));
        Assert.Equal(ReportValidation.ReasonInvalid.Message, ProblemOf(reason, isOffer: !isOffer));
    }

    [Theory]
    [InlineData("SUSPICIOUS_BEHAVIOR")]
    [InlineData("OTHER")]
    public void A_fraud_and_something_else_need_ten_characters(string reason)
    {
        foreach (var isOffer in new[] { false, true })
        {
            Assert.Equal(ReportValidation.DetailsNeeded.Message, ProblemOf(reason, isOffer: isOffer));
            Assert.Equal(ReportValidation.DetailsNeeded.Message, ProblemOf(reason, "  too short  ", isOffer));
            Assert.Null(ProblemOf(reason, "  just enough  ", isOffer));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("WRONG_COLOUR")]
    [InlineData("wrong_phone")]
    public void Any_other_reason_is_refused(string? reason) =>
        Assert.Equal(ReportValidation.ReasonInvalid.Message, ProblemOf(reason));

    [Fact]
    public void A_text_is_trimmed_bounded_and_holds_nothing_unseen()
    {
        ValidReport Valid(string details) =>
            ReportValidation.Check(new ReportRequest(Branch, null, "WRONG_PHONE", details)).Value!;

        Assert.Equal("Line one\nline two", Valid("  Line one\nline two ").Details);
        Assert.Null(Valid("   ").Details);
        Assert.Equal(500, Valid(new string('a', 500)).Details!.Length);
        Assert.Equal(ReportValidation.DetailsInvalid.Message, ProblemOf("WRONG_PHONE", new string('a', 501)));
        Assert.Equal(ReportValidation.DetailsInvalid.Message, ProblemOf("WRONG_PHONE", "call " + (char)0x202E + "321"));
    }

    [Fact]
    public void A_report_names_a_shop() =>
        Assert.Equal(ReportValidation.BranchRequired,
            ReportValidation.Check(new ReportRequest(null, null, "WRONG_PHONE", null)).Error);
}
