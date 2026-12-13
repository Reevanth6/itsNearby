using ItsNearby.Infrastructure;
using ItsNearby.Modules.Analytics;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The worker's part of the Analytics module (ST-041, 03 §3.9): the raw events' monthly partitions are kept by a
/// daily job, and settings that would break the retention, the click limit or the rank check stop the host starting.
/// </summary>
public sealed class AnalyticsJobRegistrationTests
{
    [Fact]
    public void The_partition_job_runs_daily()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SystemClock());

        AnalyticsModule.RegisterJobs(services, Configuration());
        using var provider = services.BuildServiceProvider();

        var handler = Assert.Single(provider.GetServices<IJobHandler>());
        Assert.Equal("analytics.partition-maintenance", handler.JobType);
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
        Assert.Equal(90, provider.GetRequiredService<AnalyticsOptions>().RawEventRetentionDays);
        // ARC-04.8: a daily schedule passes the worker's startup check.
        RecurringJob.EnsureValid([EventPartitionMaintenance.Schedule], new HashSet<string> { handler.JobType },
            TimeSpan.FromDays(7));
    }

    [Theory]
    [InlineData("Analytics:RawEventRetentionDays")]
    [InlineData("Analytics:ContactClicks:PerUserPerMinute")]
    [InlineData("Analytics:ContactClicks:MaxRankPosition")]
    public void A_setting_of_zero_stops_the_host_starting(string key)
    {
        var configuration = Configuration((key, "0"));

        var error = Assert.Throws<InvalidOperationException>(
            () => AnalyticsModule.RegisterJobs(new ServiceCollection(), configuration));

        Assert.Contains(key, error.Message);
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting =>
                new KeyValuePair<string, string?>(setting.Key, setting.Value)))
            .Build();
}
