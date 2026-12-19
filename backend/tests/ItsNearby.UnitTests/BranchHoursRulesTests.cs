using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-053 slice a2: API-40.10's checks (01 §4.6; design §14, architect F10; security review ST-053 S-6) and the
/// "HH:mm" times API-40.10 and API-40.11 share.
/// </summary>
public sealed class BranchHoursRulesTests
{
    private const int Limit = 63;

    private static RegularHoursInput Interval(int day, string opensAt, string closesAt, string kind = "OPENING") =>
        new(kind, day, opensAt, closesAt);

    private static Result<IReadOnlyList<CheckedInterval>> Check(params RegularHoursInput?[] regular) =>
        BranchHoursRules.Check(new SetBranchHoursRequest(regular), Limit);

    private static List<(string Field, string Code)> ErrorsOf(Result<IReadOnlyList<CheckedInterval>> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error!.Code);
        return result.Error!.Errors!.Select(error => (error.Field, error.Code)).ToList();
    }

    [Theory]
    [InlineData("00:00", false, 0)]
    [InlineData("23:59", false, 1439)]
    [InlineData("24:00", true, 1440)]
    [InlineData("09:30", true, 570)]
    public void A_time_is_its_minutes_since_midnight(string text, bool isClose, int minutes)
    {
        Assert.Equal(minutes, HoursOfDay.MinutesOf(text, isClose));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("24:00", false)]
    [InlineData("24:01", true)]
    [InlineData("9:30", true)]
    [InlineData("09:60", true)]
    [InlineData("09:30\n", true)]
    [InlineData("09:30:00", true)]
    public void Anything_else_is_no_time(string? text, bool isClose)
    {
        Assert.Null(HoursOfDay.MinutesOf(text, isClose));
    }

    [Fact]
    public void A_week_of_every_kind_with_overnight_and_whole_day_intervals_is_kept_in_the_order_sent()
    {
        var hours = Check(Interval(1, "09:00", "13:00"), Interval(1, "13:00", "21:00"), Interval(7, "22:00", "02:00"),
            Interval(1, "02:00", "09:00"), Interval(2, "00:00", "24:00", "SERVICE"),
            Interval(3, "20:00", "08:00", "EMERGENCY"));

        Assert.True(hours.IsSuccess);
        Assert.Equal(["OPENING 1 09:00-13:00", "OPENING 1 13:00-21:00", "OPENING 7 22:00-02:00",
            "OPENING 1 02:00-09:00", "SERVICE 2 00:00-24:00", "EMERGENCY 3 20:00-08:00"],
            hours.Value.Select(interval =>
                $"{interval.ScheduleKind} {interval.DayOfWeek} {interval.OpensAt}-{interval.ClosesAt}"));
    }

    [Fact]
    public void An_empty_week_clears_the_hours()
    {
        Assert.Empty(Check().Value!);
    }

    [Fact]
    public void Each_bad_interval_is_named_with_its_reason_in_the_order_sent()
    {
        var errors = ErrorsOf(Check(null, Interval(1, "09:00", "10:00", "LUNCH"), new RegularHoursInput(null, 1,
            "09:00", "10:00"), new RegularHoursInput("OPENING", null, "09:00", "10:00"), Interval(0, "09:00", "10:00"),
            Interval(8, "09:00", "10:00"), Interval(1, "24:00", "10:00"), Interval(1, "09:00", null!),
            Interval(1, "10:00", "10:00")));

        Assert.Equal([("regular[0]", "required"), ("regular[1]", "invalid_kind"), ("regular[2]", "invalid_kind"),
            ("regular[3]", "invalid_day"), ("regular[4]", "invalid_day"), ("regular[5]", "invalid_day"),
            ("regular[6]", "invalid_time"), ("regular[7]", "invalid_time"), ("regular[8]", "empty_interval")],
            errors);
    }

    [Fact]
    public void The_list_is_required_and_no_longer_than_the_limit()
    {
        Assert.Equal([("regular", "required")], ErrorsOf(BranchHoursRules.Check(new SetBranchHoursRequest(null),
            Limit)));
        Assert.Equal([("regular", "too_many_intervals")], ErrorsOf(BranchHoursRules.Check(new SetBranchHoursRequest(
            [Interval(1, "09:00", "10:00"), Interval(2, "09:00", "10:00")]), maxIntervals: 1)));
    }

    [Fact]
    public void A_day_has_at_most_three_intervals_of_a_kind()
    {
        var errors = ErrorsOf(Check(Interval(1, "06:00", "07:00"), Interval(1, "08:00", "09:00"),
            Interval(1, "10:00", "11:00"), Interval(1, "12:00", "13:00"), Interval(1, "12:00", "13:00", "SERVICE")));

        Assert.Equal([("regular[3]", "too_many_intervals")], errors);
    }

    [Fact]
    public void Intervals_of_a_kind_may_touch_but_not_overlap_and_other_kinds_may()
    {
        var errors = ErrorsOf(Check(Interval(1, "09:00", "13:00"), Interval(1, "12:59", "14:00"),
            Interval(1, "13:00", "14:00", "SERVICE"), Interval(1, "13:30", "15:00", "EMERGENCY")));

        Assert.Equal([("regular[1]", "overlap")], errors);
    }

    [Fact]
    public void An_overnight_part_counts_against_the_next_day_and_sunday_night_against_monday()
    {
        var errors = ErrorsOf(Check(Interval(2, "22:00", "03:00"), Interval(3, "02:00", "05:00"),
            Interval(7, "23:00", "01:00"), Interval(1, "00:30", "02:00"), Interval(1, "01:00", "04:00", "SERVICE")));

        Assert.Equal([("regular[1]", "overlap"), ("regular[3]", "overlap")], errors);
    }

    [Fact]
    public void An_overlap_names_the_interval_it_overlaps()
    {
        var result = Check(Interval(5, "09:00", "13:00"), Interval(5, "10:00", "11:00"));

        Assert.Equal("Overlaps regular[0], day 5 09:00–13:00.", Assert.Single(result.Error!.Errors!).Message);
    }
}
