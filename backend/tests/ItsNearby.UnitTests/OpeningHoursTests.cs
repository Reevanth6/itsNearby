using System.Globalization;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-040: open now and the next change (01 §4.6, PROV-05, AC-PROV-05), in Asia/Kolkata. 2026-12-14 is a Monday.
/// </summary>
public sealed class OpeningHoursTests
{
    private const int Monday = 1;
    private const int Friday = 5;
    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    [Fact]
    public void A_branch_is_open_inside_its_weekly_hours_until_they_close()
    {
        var hours = Weekly(EveryDay.Select(day => Opening(day, "09:00", "18:00")));

        var state = hours.StateAt(At("2026-12-14T10:00"), isBusinessClosed: false);

        Assert.Equal(new OpenState(true, new HoursChange(At("2026-12-14T18:00"), false)), state);
    }

    [Fact]
    public void A_branch_opens_at_its_opening_time()
    {
        var hours = Weekly(EveryDay.Select(day => Opening(day, "09:00", "18:00")));

        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-14T09:00"), true)),
            hours.StateAt(At("2026-12-14T08:59"), isBusinessClosed: false));
        Assert.True(hours.StateAt(At("2026-12-14T09:00"), isBusinessClosed: false).IsOpenNow);
        Assert.False(hours.StateAt(At("2026-12-14T18:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void A_holiday_overrides_the_weekly_hours()
    {
        // AC-PROV-05: a Monday holiday closes Monday; Tuesday's hours open next.
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Closed("2026-12-14", "2026-12-14")]);

        var state = hours.StateAt(At("2026-12-14T10:00"), isBusinessClosed: false);

        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-15T09:00"), true)), state);
    }

    [Fact]
    public void Hours_that_cross_midnight_stay_open_into_the_next_day()
    {
        var hours = Weekly([Opening(Friday, "18:00", "02:00")]);

        var state = hours.StateAt(At("2026-12-19T01:00"), isBusinessClosed: false);

        Assert.Equal(new OpenState(true, new HoursChange(At("2026-12-19T02:00"), false)), state);
    }

    [Fact]
    public void A_holiday_yesterday_closes_yesterdays_hours_after_midnight_too()
    {
        // Architect review: Friday's holiday closes its 18:00-02:00, so 01:00 on Saturday is closed.
        var hours = new OpeningHours([Opening(Friday, "18:00", "02:00")], [Closed("2026-12-18", "2026-12-18")]);

        var state = hours.StateAt(At("2026-12-19T01:00"), isBusinessClosed: false);

        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-25T18:00"), true)), state);
    }

    [Fact]
    public void A_branch_open_all_day_every_day_never_changes()
    {
        var hours = Weekly(EveryDay.Select(day => Opening(day, "00:00", "24:00")));

        Assert.Equal(new OpenState(true, null), hours.StateAt(At("2026-12-14T03:00"), isBusinessClosed: false));
    }

    [Fact]
    public void A_day_open_until_24_00_closes_at_midnight()
    {
        var hours = Weekly([Opening(Monday, "00:00", "24:00")]);

        var state = hours.StateAt(At("2026-12-14T12:00"), isBusinessClosed: false);

        Assert.Equal(new OpenState(true, new HoursChange(At("2026-12-15T00:00"), false)), state);
    }

    [Fact]
    public void Special_hours_replace_the_days_weekly_hours()
    {
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Special("2026-12-14", "10:00", "14:00")]);

        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-14T10:00"), true)),
            hours.StateAt(At("2026-12-14T09:30"), isBusinessClosed: false));
        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-15T09:00"), true)),
            hours.StateAt(At("2026-12-14T15:00"), isBusinessClosed: false));
    }

    [Fact]
    public void Special_hours_that_overlap_open_as_one_period()
    {
        // 10-14 and 13-18 join; 11-12 lies inside them.
        var hours = new OpeningHours([Opening(Monday, "09:00", "10:00")],
            [Special("2026-12-14", "10:00", "14:00"), Special("2026-12-14", "11:00", "12:00"),
             Special("2026-12-14", "13:00", "18:00")]);

        Assert.Equal(new OpenState(true, new HoursChange(At("2026-12-14T18:00"), false)),
            hours.StateAt(At("2026-12-14T11:30"), isBusinessClosed: false));
    }

    [Fact]
    public void A_closure_wins_over_special_hours_on_the_same_day()
    {
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Special("2026-12-14", "10:00", "14:00"), Closed("2026-12-14", "2026-12-14")]);

        Assert.False(hours.StateAt(At("2026-12-14T11:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void Special_hours_without_times_add_no_opening()
    {
        // ck_special_times forbids the row; if one ever came, it must not open the day or fail the profile.
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [new SpecialDay(Date("2026-12-14"), Date("2026-12-14"), "SPECIAL_HOURS", Time("10:00"), null)]);

        Assert.False(hours.StateAt(At("2026-12-14T11:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void An_emergency_only_day_is_closed_for_open_now()
    {
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [new SpecialDay(Date("2026-12-14"), Date("2026-12-14"), "EMERGENCY_ONLY", Time("00:00"), Time("24:00"))]);

        Assert.False(hours.StateAt(At("2026-12-14T11:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void A_closed_business_is_closed_whatever_its_hours()
    {
        // 01 §4.6 priority 1: a temporarily or permanently closed business (ProfileBuilder decides which).
        var hours = Weekly(EveryDay.Select(day => Opening(day, "00:00", "24:00")));

        Assert.Equal(new OpenState(false, null), hours.StateAt(At("2026-12-14T12:00"), isBusinessClosed: true));
    }

    [Fact]
    public void A_branch_without_weekly_hours_has_hours_not_provided()
    {
        // Special rows alone, or emergency hours alone, don't say when the branch is open.
        var hours = new OpeningHours([new WeeklyInterval("EMERGENCY", Monday, Time("00:00"), Time("24:00"))],
            [Special("2026-12-14", "10:00", "14:00")]);

        Assert.Equal(new OpenState(null, null), hours.StateAt(At("2026-12-14T11:00"), isBusinessClosed: false));
    }

    [Fact]
    public void Service_hours_decide_when_a_branch_has_no_opening_hours()
    {
        var hours = Weekly([new WeeklyInterval("SERVICE", Monday, Time("07:00"), Time("21:00"))]);

        Assert.True(hours.StateAt(At("2026-12-14T20:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void Opening_hours_decide_over_service_and_emergency_hours()
    {
        var hours = Weekly([
            Opening(Monday, "09:00", "12:00"),
            new WeeklyInterval("SERVICE", Monday, Time("09:00"), Time("20:00")),
            new WeeklyInterval("EMERGENCY", Monday, Time("00:00"), Time("24:00")),
        ]);

        Assert.False(hours.StateAt(At("2026-12-14T15:00"), isBusinessClosed: false).IsOpenNow);
    }

    [Fact]
    public void The_next_opening_may_be_a_week_away()
    {
        var hours = Weekly([Opening(Monday, "09:00", "18:00")]);

        Assert.Equal(new OpenState(false, new HoursChange(At("2026-12-21T09:00"), true)),
            hours.StateAt(At("2026-12-15T10:00"), isBusinessClosed: false));
    }

    [Fact]
    public void The_next_opening_comes_after_a_long_holiday()
    {
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Closed("2026-12-14", "2027-01-31")]);

        Assert.Equal(new OpenState(false, new HoursChange(At("2027-02-01T09:00"), true)),
            hours.StateAt(At("2026-12-20T10:00"), isBusinessClosed: false));
    }

    [Fact]
    public void Nothing_changes_when_a_closure_outlasts_the_look_ahead()
    {
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Closed("2026-12-14", "2028-12-31")]);

        Assert.Equal(new OpenState(false, null), hours.StateAt(At("2026-12-14T10:00"), isBusinessClosed: false));
    }

    [Fact]
    public void An_opening_just_past_the_look_ahead_is_not_reported()
    {
        // Closed for 366 days from 08:00; the opening at 09:00 on day 367 is an hour past the look-ahead.
        var hours = new OpeningHours(EveryDay.Select(day => Opening(day, "09:00", "18:00")).ToList(),
            [Closed("2026-12-14", "2027-12-14")]);

        Assert.Equal(new OpenState(false, null), hours.StateAt(At("2026-12-14T08:00"), isBusinessClosed: false));
        Assert.Equal(new OpenState(false, new HoursChange(At("2027-12-15T09:00"), true)),
            hours.StateAt(At("2026-12-14T10:00"), isBusinessClosed: false));
    }

    [Fact]
    public void The_day_is_the_day_in_bengaluru_not_in_utc()
    {
        // 2026-12-13T19:00Z is 00:30 on Monday in Bengaluru, still Sunday in UTC.
        var hours = Weekly([Opening(Monday, "00:00", "01:00")]);
        var now = new DateTimeOffset(2026, 12, 13, 19, 0, 0, TimeSpan.Zero);

        Assert.True(hours.StateAt(now, isBusinessClosed: false).IsOpenNow);
        Assert.Equal(new DateOnly(2026, 12, 14), OpeningHours.LocalDate(now));
    }

    [Fact]
    public void A_card_is_open_from_todays_and_yesterdays_hours()
    {
        // ST-040 slice 2: a card's openNow; Friday's 18:00–02:00 is still open early on Saturday.
        var hours = Weekly([Opening(Monday, "09:00", "18:00"), Opening(Friday, "18:00", "02:00")]);

        Assert.True(hours.IsOpenAt(At("2026-12-14T10:00"), isBusinessClosed: false));
        Assert.False(hours.IsOpenAt(At("2026-12-14T18:00"), isBusinessClosed: false));
        Assert.True(hours.IsOpenAt(At("2026-12-19T01:00"), isBusinessClosed: false));
        Assert.False(hours.IsOpenAt(At("2026-12-19T02:00"), isBusinessClosed: false));
    }

    [Fact]
    public void A_card_is_closed_on_a_holiday_for_a_closed_business_and_unknown_without_hours()
    {
        // AC-PROV-05 and 01 §4.6, as StateAt.
        var holiday = new OpeningHours([Opening(Monday, "09:00", "18:00")], [Closed("2026-12-14", "2026-12-14")]);
        var open = Weekly([Opening(Monday, "09:00", "18:00")]);

        Assert.False(holiday.IsOpenAt(At("2026-12-14T10:00"), isBusinessClosed: false));
        Assert.False(open.IsOpenAt(At("2026-12-14T10:00"), isBusinessClosed: true));
        Assert.Null(Weekly([]).IsOpenAt(At("2026-12-14T10:00"), isBusinessClosed: false));
    }

    [Fact]
    public void The_filters_periods_are_cut_to_the_window_and_skip_a_holiday()
    {
        // ST-040 slice 2: what search.branch_availability stores. Sunday's 22:00–02:00 runs into the window; Tuesday
        // is a holiday; Wednesday's hours run past the window's end.
        var hours = new OpeningHours(
            [Opening(7, "22:00", "02:00"), Opening(Monday, "09:00", "18:00"), Opening(3, "09:00", "18:00")],
            [Closed("2026-12-15", "2026-12-15")]);

        var periods = hours.PeriodsBetween(At("2026-12-14T01:00"), At("2026-12-16T12:00"), isBusinessClosed: false);

        Assert.Equal(
            [
                (At("2026-12-14T01:00"), At("2026-12-14T02:00")),
                (At("2026-12-14T09:00"), At("2026-12-14T18:00")),
                (At("2026-12-16T09:00"), At("2026-12-16T12:00"))
            ],
            periods);
    }

    [Fact]
    public void A_closed_business_or_one_without_hours_has_no_periods()
    {
        // 01 §4.6: neither is ever "open now", so the filter leaves both out.
        var hours = Weekly(EveryDay.Select(day => Opening(day, "00:00", "24:00")));

        Assert.Empty(hours.PeriodsBetween(At("2026-12-14T00:00"), At("2026-12-22T00:00"), isBusinessClosed: true));
        Assert.Empty(Weekly([]).PeriodsBetween(At("2026-12-14T00:00"), At("2026-12-22T00:00"), false));
    }

    [Fact]
    public void A_cards_today_hours_are_the_dates_effective_intervals_in_order()
    {
        // 03 §4.7 todayHours: weekly hours in order of opening; a special day's own hours; none on a holiday.
        var hours = new OpeningHours([Opening(Monday, "16:00", "20:00"), Opening(Monday, "09:00", "13:00")],
            [Special("2026-12-21", "10:00", "14:00"), Closed("2026-12-28", "2026-12-28")]);

        Assert.Equal([(Time("09:00"), Time("13:00")), (Time("16:00"), Time("20:00"))],
            hours.IntervalsOn(Date("2026-12-14"), isBusinessClosed: false));
        Assert.Equal([(Time("10:00"), Time("14:00"))], hours.IntervalsOn(Date("2026-12-21"), false));
        Assert.Empty(hours.IntervalsOn(Date("2026-12-28"), isBusinessClosed: false));
        Assert.Empty(hours.IntervalsOn(Date("2026-12-14"), isBusinessClosed: true));
        Assert.Empty(Weekly([]).IntervalsOn(Date("2026-12-14"), isBusinessClosed: false));
    }

    private static OpeningHours Weekly(IEnumerable<WeeklyInterval> rows) => new(rows.ToList(), []);

    private static WeeklyInterval Opening(int day, string opensAt, string closesAt) =>
        new("OPENING", day, Time(opensAt), Time(closesAt));

    private static SpecialDay Closed(string from, string to) => new(Date(from), Date(to), "CLOSED", null, null);

    private static SpecialDay Special(string date, string opensAt, string closesAt) =>
        new(Date(date), Date(date), "SPECIAL_HOURS", Time(opensAt), Time(closesAt));

    /// <summary>"HH:mm"; "24:00" is a whole day, as Postgres stores it.</summary>
    private static TimeSpan Time(string text) =>
        TimeSpan.FromMinutes(int.Parse(text[..2], CultureInfo.InvariantCulture) * 60
            + int.Parse(text[3..], CultureInfo.InvariantCulture));

    private static DateOnly Date(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>A Bengaluru local time.</summary>
    private static DateTimeOffset At(string localTime) =>
        DateTimeOffset.Parse(localTime + "+05:30", CultureInfo.InvariantCulture);
}
