using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;

namespace ItsNearby.UnitTests;

/// <summary>ST-017 retention settings (05 §4, provisional per OD-11) and recurring-job windows (ARC-04.8).</summary>
public sealed class RetentionOptionsTests
{
    [Fact]
    public void Identity_retention_defaults_follow_05_section_4()
    {
        var options = new IdentityRetentionOptions();

        options.EnsureValid();

        Assert.Equal((24, 30), (options.SignInCodeHours, options.SessionDaysAfterExpiry));
    }

    [Fact]
    public void Sign_in_codes_cannot_be_purged_before_the_daily_send_limit_stops_counting_them()
    {
        // T-01: purging codes younger than 24 h would let the per-phone daily limit reset early.
        var options = new IdentityRetentionOptions { SignInCodeHours = 23 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains("Identity:Retention:SignInCodeHours", error.Message);
    }

    [Fact]
    public void Sessions_must_be_kept_for_some_time_after_expiry()
    {
        var options = new IdentityRetentionOptions { SessionDaysAfterExpiry = 0 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains("Identity:Retention:SessionDaysAfterExpiry", error.Message);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(7, 0)]
    public void Unusable_job_retention_stops_startup(int finishedJobDays, int deadJobDays)
    {
        var options = new PlatformRetentionOptions { FinishedJobDays = finishedJobDays, DeadJobDays = deadJobDays };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.StartsWith("Platform:Retention:", error.Message);
    }

    [Fact]
    public void Job_retention_defaults_are_7_days_and_30_days_for_dead_jobs()
    {
        var options = new PlatformRetentionOptions();

        options.EnsureValid();

        Assert.Equal((7, 30), (options.FinishedJobDays, options.DeadJobDays));
    }

    [Fact]
    public void A_recurring_window_starts_at_the_utc_multiple_of_its_interval()
    {
        // Every worker replica must agree on the window, whatever its local offset.
        var hourly = new RecurringJob("test", TimeSpan.FromHours(1));
        var ist = new DateTimeOffset(2026, 12, 1, 16, 47, 13, TimeSpan.FromHours(5.5)); // 11:17:13 UTC

        var window = hourly.WindowStart(ist);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero), window);
    }
}
