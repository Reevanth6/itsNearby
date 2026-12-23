using System.Globalization;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>ST-017 retention settings (05 §4, provisional per OD-11) and recurring-job windows (ARC-04.8).</summary>
public sealed class RetentionOptionsTests
{
    [Fact]
    public void Identity_retention_defaults_follow_05_section_4()
    {
        var options = new IdentityRetentionOptions();

        options.EnsureValid();

        Assert.Equal((24, 30), (options.OtpChallengeHours, options.SessionDaysAfterExpiry));
    }

    [Fact]
    public void Otp_challenges_cannot_be_purged_before_the_daily_send_limit_stops_counting_them()
    {
        // T-01: purging challenges younger than 24 h would let the per-phone daily limit reset early.
        var options = new IdentityRetentionOptions { OtpChallengeHours = 23 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains("Identity:Retention:OtpChallengeHours", error.Message);
    }

    [Fact]
    public void Staff_look_ups_must_be_kept_while_their_limit_counts_them()
    {
        var options = new IdentityRetentionOptions { StaffLookupHours = 0 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains("Identity:Retention:StaffLookupHours", error.Message);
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

        var window = hourly.GetWindowStart(ist);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero), window);
    }

    [Theory]
    [InlineData("fi-FI")] // "." as the time separator
    [InlineData("th-TH")] // Buddhist calendar year
    [InlineData("en-IN")]
    public void The_dedup_key_is_the_same_on_every_replica_whatever_its_locale(string culture)
    {
        // ARC-04.8: replicas with different locales must build the same key, or a window would run twice.
        var hourly = new RecurringJob("platform.retention-cleanup", TimeSpan.FromHours(1));
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            var key = hourly.GetDedupKey(new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero));

            Assert.Equal("platform.retention-cleanup:2026-12-01T11:00Z", key);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    public static TheoryData<string, string, double> UnusableSchedules => new()
    {
        { "has no job handler", "test.no-handler", 60 },
        { "whole number of minutes", "test.handled", 0.5 },
        { "whole number of minutes", "test.handled", 90.5 },
        { "less often than finished jobs are kept", "test.handled", 20160 }
    };

    [Theory]
    [MemberData(nameof(UnusableSchedules))]
    public void Unusable_schedules_are_refused(string reason, string type, double intervalMinutes)
    {
        // ARC-04.8: a schedule without a handler queues jobs forever; sub-minute windows collide in the dedup key;
        // a window longer than job retention could run again once its finished job is purged.
        var job = new RecurringJob(type, TimeSpan.FromMinutes(intervalMinutes));

        var error = Assert.Throws<InvalidOperationException>(() =>
            RecurringJob.EnsureValid([job], new HashSet<string> { "test.handled" }, TimeSpan.FromDays(7)));

        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void The_worker_registration_wires_the_hourly_platform_purge()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Platform:Retention:FinishedJobDays"] = "3" })
            .Build();
        services.AddSingleton<IClock, SystemClock>(); // the worker registers the clock itself

        PlatformJobs.Register(services, configuration);

        using var provider = services.BuildServiceProvider();
        Assert.Equal(3, provider.GetRequiredService<PlatformRetentionOptions>().FinishedJobDays);
        Assert.Contains(provider.GetServices<IJobHandler>(), handler => handler is PlatformRetentionCleanup);
        Assert.Contains(PlatformRetentionCleanup.Schedule, provider.GetServices<RecurringJob>());
    }

    [Fact]
    public void An_hourly_schedule_with_a_handler_is_valid()
    {
        RecurringJob.EnsureValid([PlatformRetentionCleanup.Schedule],
            new HashSet<string> { PlatformRetentionCleanup.JobTypeName },
            new PlatformRetentionOptions().ShortestJobRetention);
    }
}
