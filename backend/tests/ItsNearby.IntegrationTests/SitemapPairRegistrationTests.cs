using ItsNearby.Infrastructure;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-042: the worker's daily count of the sitemap's pairs, and the "Search:Sitemap" settings the worker ships with
/// (the API reads the same section).
/// </summary>
public sealed class SitemapPairRegistrationTests
{
    [Fact]
    public void The_worker_counts_the_pairs_daily_with_the_shipped_settings()
    {
        var services = new ServiceCollection().AddSingleton<IClock>(new SystemClock());
        var settings = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"), optional: false)
            .Build();

        SearchModule.RegisterSitemap(services, settings);
        using var provider = services.BuildServiceProvider();

        var handler = Assert.Single(provider.GetServices<IJobHandler>());
        Assert.Equal("search.sitemap-pairs-refresh", handler.JobType);
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
        var options = provider.GetRequiredService<SitemapPairOptions>();
        Assert.Equal((3, 60, 40_000),
            (options.MinimumFirstPartyCount, options.RefreshTimeoutSeconds, options.MaxListedPairs));
        RecurringJob.EnsureValid([SitemapPairRefreshJob.Schedule], new HashSet<string> { handler.JobType },
            TimeSpan.FromDays(7));
    }

    [Theory]
    [InlineData("MinimumFirstPartyCount")]
    [InlineData("RefreshTimeoutSeconds")]
    [InlineData("MaxListedPairs")]
    public void A_setting_under_one_stops_the_host_starting(string setting)
    {
        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>($"Search:Sitemap:{setting}", "0")])
            .Build();

        var refusal = Assert.Throws<InvalidOperationException>(
            () => SearchModule.RegisterSitemap(new ServiceCollection(), settings));

        Assert.Equal($"Search:Sitemap:{setting} must be greater than 0.", refusal.Message);
    }
}
