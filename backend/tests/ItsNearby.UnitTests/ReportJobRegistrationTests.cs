using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.Modules.Trust;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>
/// The worker's part of the Trust module (ST-071 design §3, §7): what reports keep of people goes by an hourly job, and
/// the overdue cases are counted. A setting that would keep it for ever, or take no report, stops the host starting.
/// </summary>
public sealed class ReportJobRegistrationTests
{
    [Fact]
    public void The_purge_runs_hourly_and_the_overdue_cases_are_counted()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SystemClock());

        TrustModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var handler = Assert.Single(provider.GetServices<IJobHandler>());
        var schedule = Assert.Single(provider.GetServices<RecurringJob>());
        Assert.Equal(TimeSpan.FromHours(1), schedule.Interval);
        // ARC-04.8: the schedule names the handler, and passes the worker's startup check.
        RecurringJob.EnsureValid([schedule], new HashSet<string> { handler.JobType }, TimeSpan.FromDays(1));
        var gauge = Assert.Single(provider.GetServices<IDatabaseGaugeSource>());
        Assert.Equal(ReportsOverdueGauge.ReportsOverdue, Assert.Single(gauge.Gauges).Name);
    }

    [Fact]
    public void A_setting_of_zero_stops_the_worker_starting()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Trust:Reports:KeysKeptDays", "0")]).Build();

        var error = Assert.Throws<InvalidOperationException>(
            () => TrustModule.RegisterJobs(new ServiceCollection(), configuration));

        Assert.Contains("KeysKeptDays", error.Message);
    }
}
