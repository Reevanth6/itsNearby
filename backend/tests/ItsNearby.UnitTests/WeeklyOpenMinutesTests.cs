using System.Globalization;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-040 slice 2 (design §11): the weekly pattern the search's open-now filter matches the request's minute against
/// comes from the same rule as open now (01 §4.6). On every date without special hours, "the pattern holds the minute
/// of the week" and <see cref="OpeningHours.IsOpenAt"/> agree. 2026-12-14 is a Monday.
/// </summary>
public sealed class WeeklyOpenMinutesTests
{
    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    public static TheoryData<string, WeeklyInterval[]> WeeklyHours => new()
    {
        { "every day 09:00 to 21:00", EveryDay.Select(day => Opening(day, "09:00", "21:00")).ToArray() },
        { "split days", [Opening(1, "09:00", "13:00"), Opening(1, "14:30", "19:00"), Opening(3, "10:00", "18:00")] },
        { "overnight, Sunday into Monday", [Opening(5, "18:00", "02:00"), Opening(7, "22:00", "03:30")] },
        { "open all day", EveryDay.Select(day => Opening(day, "00:00", "24:00")).ToArray() },
        { "service hours only", [Service(2, "08:00", "20:00"), Service(6, "23:00", "01:00")] },
        { "opening hours win over service hours", [Opening(1, "09:00", "12:00"), Service(1, "06:00", "23:00")] }
    };

    [Theory]
    [MemberData(nameof(WeeklyHours))]
    public void The_pattern_holds_exactly_the_minutes_open_now_says_are_open(string name, WeeklyInterval[] rows)
    {
        var hours = new OpeningHours(rows, []);

        var pattern = hours.WeeklyOpenMinutes(isBusinessClosed: false)!;

        var monday = At("2026-12-14T00:00");
        for (var minute = 0; minute < IndiaWeek.MinutesPerWeek; minute++)
        {
            var moment = monday.AddMinutes(minute);
            Assert.True(hours.IsOpenAt(moment, isBusinessClosed: false) == Holds(pattern, minute),
                $"{name}: {moment:ddd HH:mm}");
        }
    }

    [Fact]
    public void Touching_and_overlapping_hours_become_one_span()
    {
        // Monday's evening runs past midnight into Tuesday's morning hours; Sunday's night wraps to Monday 00:00.
        var hours = new OpeningHours(
            [Opening(1, "18:00", "01:00"), Opening(2, "00:30", "09:00"), Opening(7, "20:00", "02:00")], []);

        Assert.Equal([(0, 120), (1080, 1980), (9840, 10080)], hours.WeeklyOpenMinutes(isBusinessClosed: false));
    }

    [Fact]
    public void A_closed_business_has_no_open_minutes_and_hours_not_provided_have_no_pattern()
    {
        var hours = new OpeningHours([Opening(1, "09:00", "18:00")], []);

        Assert.Empty(hours.WeeklyOpenMinutes(isBusinessClosed: true)!);
        Assert.Null(new OpeningHours([], []).WeeklyOpenMinutes(isBusinessClosed: false));
    }

    [Fact]
    public void Times_with_seconds_round_inwards_so_the_filter_fails_closed()
    {
        // 09:00:30 to 09:01:10 holds no whole minute, so it adds nothing; 10:00:30 to 11:00:30 holds 10:01 to 11:00.
        var hours = new OpeningHours(
            [new WeeklyInterval("OPENING", 1, new TimeSpan(9, 0, 30), new TimeSpan(9, 1, 10)),
             new WeeklyInterval("OPENING", 1, new TimeSpan(10, 0, 30), new TimeSpan(11, 0, 30))], []);

        Assert.Equal([(601, 660)], hours.WeeklyOpenMinutes(isBusinessClosed: false));
    }

    [Fact]
    public void The_special_dates_are_the_spans_of_the_special_hours_rows()
    {
        var holiday = new SpecialDay(Date("2026-12-25"), Date("2026-12-26"), "CLOSED", null, null);
        var hours = new OpeningHours([Opening(1, "09:00", "18:00")], [holiday]);

        Assert.Equal([(Date("2026-12-25"), Date("2026-12-26"))], hours.SpecialDates());
    }

    [Theory]
    [InlineData("2026-12-14T00:00", 0)]
    [InlineData("2026-12-14T09:30", 570)]
    [InlineData("2026-12-20T23:59", 10079)]
    [InlineData("2026-12-21T00:00", 0)]
    public void The_minute_of_the_week_counts_from_monday_midnight_in_bengaluru(string localTime, int minute)
    {
        Assert.Equal(minute, IndiaWeek.MinuteOfWeek(At(localTime)));
        Assert.Equal(minute, IndiaWeek.MinuteOfWeek(At(localTime).ToUniversalTime()));
    }

    private static bool Holds(IReadOnlyList<(int Start, int End)> pattern, int minute) =>
        pattern.Any(range => range.Start <= minute && minute < range.End);

    private static WeeklyInterval Opening(int day, string opensAt, string closesAt) =>
        new("OPENING", day, Time(opensAt), Time(closesAt));

    private static WeeklyInterval Service(int day, string opensAt, string closesAt) =>
        new("SERVICE", day, Time(opensAt), Time(closesAt));

    /// <summary>"HH:mm"; "24:00" is a whole day, as Postgres stores it.</summary>
    private static TimeSpan Time(string text) =>
        TimeSpan.FromMinutes(int.Parse(text[..2], CultureInfo.InvariantCulture) * 60
            + int.Parse(text[3..], CultureInfo.InvariantCulture));

    private static DateOnly Date(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>A Bengaluru local time.</summary>
    private static DateTimeOffset At(string localTime) =>
        DateTimeOffset.Parse(localTime + "+05:30", CultureInfo.InvariantCulture);
}
