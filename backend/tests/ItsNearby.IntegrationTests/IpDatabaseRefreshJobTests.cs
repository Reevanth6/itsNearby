using System.Net;
using ItsNearby.Adapters.DbIp;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// 03 §1.7, DEC-013: the worker's daily job that keeps the DB-IP Lite file current, registered only when the API uses
/// DB-IP. The download itself is covered in IpGeolocationTests.
/// </summary>
public sealed class IpDatabaseRefreshJobTests
{
    [Fact]
    public void The_job_runs_daily_when_the_api_uses_db_ip()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(new SystemClock());

        IpDatabaseRefreshJob.Register(services, Configuration("DbIp"));
        using var provider = services.BuildServiceProvider();

        var handler = Assert.Single(provider.GetServices<IJobHandler>());
        Assert.Equal("adapters.ip-database-refresh", handler.JobType);
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single(provider.GetServices<RecurringJob>()).Interval);
        Assert.Equal(TimeSpan.FromSeconds(600), provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(nameof(DbIpDatabaseRefresher)).Timeout);
        // ARC-04.8: a daily schedule passes the worker's startup check.
        RecurringJob.EnsureValid([IpDatabaseRefreshJob.Schedule], new HashSet<string> { handler.JobType },
            TimeSpan.FromDays(7));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Fake")]
    public void There_is_no_job_while_the_api_uses_the_fake(string? provider)
    {
        var services = new ServiceCollection();

        IpDatabaseRefreshJob.Register(services, Configuration(provider));

        Assert.Empty(services);
    }

    [Fact]
    public async Task The_job_asks_db_ip_for_the_months_file()
    {
        var server = new NotPublishedYet();
        var options = new DbIpOptions
        {
            DatabaseDirectory = Path.Combine(Path.GetTempPath(), $"itsnearby-ip-{Guid.NewGuid()}")
        };
        var job = new IpDatabaseRefreshJob(new DbIpDatabaseRefresher(new HttpClient(server), options,
            new SystemClock(), NullLogger<DbIpDatabaseRefresher>.Instance));

        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, null!, null!),
            CancellationToken.None);

        Assert.Equal(1, server.Requests);
    }

    private static IConfiguration Configuration(string? provider) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Adapters:IpGeolocator:Provider"] = provider,
            ["Adapters:IpGeolocator:DatabaseDirectory"] = Path.GetTempPath()
        }).Build();

    private sealed class NotPublishedYet : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
