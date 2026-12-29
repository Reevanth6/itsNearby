using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-053 slice a2: API-40.12's request checks and "until closing" (01 §4.7; DEC-054 item 2), and the dashboard
/// writes' "Provider" limits (security review ST-053 S-6), checked when the host starts.
/// </summary>
public sealed class LiveStatusRulesTests
{
    private static readonly LiveStatusLimits Limits = new();

    // A Monday in Asia/Kolkata, 10:00 (04:30 UTC).
    private static readonly DateTimeOffset MondayTen = new(2026, 12, 21, 4, 30, 0, TimeSpan.Zero);

    private static Result<LiveStatusChoice> Check(string? status, int? durationHours, string? until) =>
        LiveStatusRules.Check(new SetLiveStatusRequest(status, durationHours, until), Limits);

    private static OpeningHours Weekly(params (int Day, int Opens, int Closes)[] intervals) =>
        new(intervals.Select(interval => new WeeklyInterval("OPENING", interval.Day,
            TimeSpan.FromHours(interval.Opens), TimeSpan.FromHours(interval.Closes))).ToList(), []);

    private static IConfiguration Settings(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(value =>
            new KeyValuePair<string, string?>($"Provider:{value.Key}", value.Value))).Build();

    [Theory]
    [InlineData("AVAILABLE", 1, null, false)]
    [InlineData("BUSY", 4, null, false)]
    [InlineData("UNAVAILABLE", null, "CLOSING", true)]
    public void A_status_lasts_a_listed_duration_or_until_closing(string status, int? hours, string? until,
        bool isUntilClosing)
    {
        var choice = Check(status, hours, until).Value!;

        Assert.Equal((status, hours, isUntilClosing), (choice.Status, choice.DurationHours, choice.IsUntilClosing));
    }

    [Theory]
    [InlineData(null, 1, null, "status")]
    [InlineData("OPEN", 1, null, "status")]
    [InlineData("BUSY", null, null, "durationHours")]
    [InlineData("BUSY", 1, "CLOSING", "durationHours")]
    [InlineData("BUSY", 3, null, "durationHours")]
    [InlineData("BUSY", 25, null, "durationHours")]
    [InlineData("BUSY", null, "closing", "until")]
    public void Anything_else_is_refused_naming_its_field(string? status, int? hours, string? until, string field)
    {
        var result = Check(status, hours, until);

        Assert.Equal((ErrorCodes.ValidationFailed, field), (result.Error!.Code, result.Error.Errors!.Single().Field));
    }

    [Fact]
    public void Until_closing_ends_with_the_open_period_holding_now_merged_across_touching_intervals()
    {
        var hours = Weekly((1, 9, 13), (1, 13, 18), (1, 19, 21));

        Assert.Equal(new DateTimeOffset(2026, 12, 21, 12, 30, 0, TimeSpan.Zero),
            LiveStatusClosing.EndOfOpenPeriod(hours, MondayTen, maxHours: 12));
    }

    [Fact]
    public void Until_closing_is_cut_at_the_longest_status_and_given_in_utc()
    {
        var end = LiveStatusClosing.EndOfOpenPeriod(Weekly((1, 0, 24), (2, 0, 24)),
            MondayTen.ToOffset(TimeSpan.FromHours(5.5)), maxHours: 12);

        Assert.Equal((MondayTen.AddHours(12), TimeSpan.Zero), (end!.Value, end.Value.Offset));
    }

    [Fact]
    public void Yesterdays_overnight_hours_still_open_now_count()
    {
        // Sunday 22:00 to Monday 11:00.
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 5, 30, 0, TimeSpan.Zero),
            LiveStatusClosing.EndOfOpenPeriod(Weekly((7, 22, 11)), MondayTen, maxHours: 12));
    }

    [Fact]
    public void A_closed_branch_or_one_without_hours_has_no_closing()
    {
        Assert.Null(LiveStatusClosing.EndOfOpenPeriod(Weekly((1, 11, 18)), MondayTen, maxHours: 12));
        Assert.Null(LiveStatusClosing.EndOfOpenPeriod(Weekly((1, 6, 10)), MondayTen, maxHours: 12));
        Assert.Null(LiveStatusClosing.EndOfOpenPeriod(Weekly(), MondayTen, maxHours: 12));
        var closedToday = new OpeningHours([new WeeklyInterval("OPENING", 1, TimeSpan.FromHours(9),
            TimeSpan.FromHours(18))], [new SpecialDay(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21), "CLOSED",
            null, null)]);
        Assert.Null(LiveStatusClosing.EndOfOpenPeriod(closedToday, MondayTen, maxHours: 12));
    }

    [Fact]
    public void Without_a_section_the_provisional_limits_apply()
    {
        var options = ProviderDashboardOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal((63, 60, 365, 10), (options.Hours.MaxIntervalsPerBranch, options.SpecialHours.MaxFutureRows,
            options.SpecialHours.MaxDaysAhead, options.OperationalStatus.ChangesPerDay));
        // DEC-072 item 1 (BUG-041).
        Assert.Equal([1, 2, 4, 8, 12, 24], options.LiveStatus.Durations);
        Assert.Equal((24, 30), (options.LiveStatus.MaxHours, options.LiveStatus.WritesPerHour));
        Assert.Equal((4, 15), (options.LiveStatus.DefaultDuration, options.LiveStatusQueue.AskAfterMinutes));
    }

    [Fact]
    public void Unset_the_preselected_duration_follows_the_durations()
    {
        // DEC-072 item 1: 4 h when offered, else the first; changing the list alone never fails the start.
        var withoutFour = ProviderDashboardOptions.From(Settings(("LiveStatus:DurationsHours:0", "3"),
            ("LiveStatus:DurationsHours:1", "6")));
        var chosen = ProviderDashboardOptions.From(Settings(("LiveStatus:DefaultHours", "2")));

        Assert.Equal((3, 2), (withoutFour.LiveStatus.DefaultDuration, chosen.LiveStatus.DefaultDuration));
    }

    [Fact]
    public void The_options_read_carries_the_configured_choices()
    {
        var options = ProviderDashboardOptions.From(Settings(("LiveStatusQueue:AskAfterMinutes", "30")));

        var read = LiveStatusOptionsDto.From(options);

        Assert.Equal([1, 2, 4, 8, 12, 24], read.DurationsHours);
        Assert.Equal((4, 24, true, 30), (read.DefaultHours, read.MaxHours, read.IsUntilClosingOffered,
            read.QueuedChangeAskAfterMinutes));
    }

    [Fact]
    public void Configured_durations_replace_the_defaults()
    {
        var options = ProviderDashboardOptions.From(Settings(("LiveStatus:DurationsHours:0", "3"),
            ("LiveStatus:DurationsHours:1", "6")));

        Assert.Equal([3, 6], options.LiveStatus.Durations);
    }

    [Theory]
    [InlineData("Hours:MaxIntervalsPerBranch", "0")]
    [InlineData("SpecialHours:MaxFutureRows", "0")]
    [InlineData("SpecialHours:MaxDaysAhead", "0")]
    [InlineData("OperationalStatus:ChangesPerDay", "0")]
    [InlineData("LiveStatus:MaxHours", "0")]
    [InlineData("LiveStatus:MaxHours", "25")]
    [InlineData("LiveStatus:DurationsHours:0", "0")]
    [InlineData("LiveStatus:DurationsHours:0", "25")]
    [InlineData("LiveStatus:WritesPerHour", "0")]
    [InlineData("LiveStatus:DefaultHours", "3")]
    [InlineData("LiveStatusQueue:AskAfterMinutes", "0")]
    [InlineData("LiveStatusQueue:AskAfterMinutes", "1441")]
    public void An_unusable_limit_stops_the_start(string key, string value)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => ProviderDashboardOptions.From(Settings((key,
            value))));

        Assert.StartsWith("Provider:", refusal.Message, StringComparison.Ordinal);
    }
}
