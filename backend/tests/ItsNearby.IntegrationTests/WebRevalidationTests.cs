using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Adapters.Resilience;
using ItsNearby.Adapters.WebRevalidation;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4c (DEC-046; design §22, §25; architect §23; security S-8, S-10): after an edit or a verification the
/// worker queues one refresh job per public branch, on the refresh jobs' own queue, and the job asks the web to drop
/// the branch's cached profile. A web that doesn't confirm never fails the job: the 300 s cache catches up.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class WebRevalidationTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    private const string Secret = "worker-and-web-shared-secret-0123456789";

    private readonly MessageLogger<WebRevalidationJob> logger = new();

    [Fact]
    public async Task An_updated_branch_queues_one_refresh_job_on_the_refresh_queue_without_a_dedup_key()
    {
        // Architect §23: no dedup key, so an edit that commits while an earlier refresh runs gets its own.
        var branchId = Guid.CreateVersion7();

        await DeliverAsync(ProviderEvents.BranchUpdated, branchId);
        await DeliverAsync(ProviderEvents.BranchUpdated, branchId);

        var jobs = await JobsForAsync(branchId);
        Assert.Equal(2, jobs.Count);
        Assert.All(jobs, job => Assert.Equal(
            (WebRevalidation.QueueName, WebRevalidationJob.JobTypeName, (string?)null, "QUEUED"),
            (job.Queue, job.Type, job.DedupKey, job.Status)));
    }

    [Fact]
    public async Task A_verified_business_queues_a_refresh_for_each_public_branch_and_none_for_a_hidden_one()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        await DeliverAsync(ProviderEvents.ProviderVerified, published.BusinessId);
        Assert.Single(await JobsForAsync(published.BranchId));

        await ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id", published.BranchId);
        await DeliverAsync(ProviderEvents.ProviderVerified, published.BusinessId);
        await ExecuteAsync("UPDATE provider.branches SET archived_at = NULL, status = 'DRAFT' WHERE id = @id",
            published.BranchId);
        await DeliverAsync(ProviderEvents.ProviderVerified, published.BusinessId);

        Assert.Single(await JobsForAsync(published.BranchId));
    }

    [Fact]
    public async Task A_live_status_queues_a_refresh_for_its_branch_only_while_it_is_public()
    {
        // ST-053 slice a2: EVT-11 is written for a draft branch too, whose profile the web never shows.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        await DeliverAsync(ProviderEvents.LiveStatusChanged, published.BranchId);
        Assert.Single(await JobsForAsync(published.BranchId));

        await ExecuteAsync("UPDATE provider.branches SET status = 'DRAFT' WHERE id = @id", published.BranchId);
        await DeliverAsync(ProviderEvents.LiveStatusChanged, published.BranchId);
        await ExecuteAsync("UPDATE provider.branches SET status = 'PUBLISHED', archived_at = now() WHERE id = @id",
            published.BranchId);
        await DeliverAsync(ProviderEvents.LiveStatusChanged, published.BranchId);

        Assert.Single(await JobsForAsync(published.BranchId));
    }

    [Fact]
    public async Task A_businesss_operational_status_queues_a_refresh_for_each_public_branch()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        await DeliverAsync(ProviderEvents.BusinessOperationalStatusChanged, published.BusinessId);

        Assert.Single(await JobsForAsync(published.BranchId));
    }

    [Fact]
    public async Task The_job_asks_the_web_to_refresh_its_branch()
    {
        var revalidator = new RecordingRevalidator();
        var branchId = Guid.CreateVersion7();

        await new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(branchId), CancellationToken.None);

        Assert.Equal([branchId], revalidator.Branches);
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_web_that_does_not_confirm_completes_the_job_with_one_warning_naming_only_the_failure()
    {
        var branchId = Guid.CreateVersion7();
        var revalidator = new RecordingRevalidator
        {
            Failure = new HttpRequestException($"POST https://web.internal/api/revalidate Bearer {Secret}")
        };

        await new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(branchId), CancellationToken.None);

        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(branchId.ToString(), warning.Message, StringComparison.Ordinal);
        Assert.Contains("HttpRequestException", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("web.internal", warning.Message, StringComparison.Ordinal);
        Assert.False(warning.HasException);
    }

    [Fact]
    public async Task An_open_circuit_completes_the_job_without_calling_the_web()
    {
        var revalidator = new RecordingRevalidator
        {
            Failure = new ExternalCallRejectedException(WebRevalidationOptions.AdapterName)
        };

        await new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(Guid.CreateVersion7()),
            CancellationToken.None);

        Assert.Contains("ExternalCallRejectedException", Assert.Single(logger.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_timeout_also_completes_the_job()
    {
        var revalidator = new RecordingRevalidator { Failure = new TimeoutException("web-revalidate") };

        await new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(Guid.CreateVersion7()),
            CancellationToken.None);

        Assert.Contains("TimeoutException", Assert.Single(logger.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_defect_that_is_no_web_failure_fails_the_job_instead_of_a_warning()
    {
        // Architect review of 651ff107: only the web call's failures are the web's.
        var revalidator = new RecordingRevalidator { Failure = new InvalidOperationException("a bad address") };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(Guid.CreateVersion7()),
                CancellationToken.None));

        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_shutdown_during_the_call_stops_the_job_so_it_runs_again()
    {
        using var stopping = new CancellationTokenSource();
        var revalidator = new RecordingRevalidator
        {
            BeforeFailing = stopping.Cancel, Failure = new TaskCanceledException()
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new WebRevalidationJob(revalidator, logger).HandleAsync(Execution(Guid.CreateVersion7()),
                stopping.Token));

        Assert.Empty(logger.Messages);
    }

    [Fact]
    public void The_shipped_worker_settings_use_the_fake_and_run_the_refresh_queue_one_at_a_time()
    {
        var settings = ShippedSettings();

        using var provider = Registered(settings, Environments.Development);

        Assert.IsType<FakeWebRevalidator>(provider.GetRequiredService<IWebRevalidator>());
        var queues = JobQueues.Read(settings);
        queues.EnsureRunsQueuesOf(provider.GetServices<IEventConsumer>());
        Assert.Equal(1, queues.ConcurrencyByQueue[WebRevalidation.QueueName]);
        var consumer = Assert.IsType<WebRevalidationConsumer>(Assert.Single(provider.GetServices<IEventConsumer>()));
        Assert.Equal((WebRevalidationConsumer.Name, Jobs.DefaultQueue),
            (consumer.ConsumerName, consumer.Queue));
        Assert.Equal(new HashSet<string>
        {
            ProviderEvents.BranchUpdated, ProviderEvents.ProviderVerified, ProviderEvents.LiveStatusChanged,
            ProviderEvents.BusinessOperationalStatusChanged, ProviderEvents.BusinessManagementChanged
        }, consumer.EventTypes);
        Assert.Equal(["event." + WebRevalidationConsumer.Name, WebRevalidationJob.JobTypeName],
            provider.GetServices<IJobHandler>().Select(handler => handler.JobType).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_http_setting_registers_the_web_call_with_its_options_and_a_bounded_answer()
    {
        using var provider = Registered(HttpSettings("https://web.internal"), Environments.Production);

        Assert.IsType<HttpWebRevalidator>(provider.GetRequiredService<IWebRevalidator>());
        Assert.Equal(Secret, provider.GetRequiredService<WebRevalidationOptions>().Secret);
        using var client = provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(WebRevalidationOptions.HttpClientName);
        Assert.Equal(16 * 1024, client.MaxResponseContentBufferSize);
    }

    [Fact]
    public async Task The_api_registers_none_of_it_and_only_publishes_the_events()
    {
        // Architect §23: the worker alone calls the web.
        await using var host = Host();
        var services = host.Auth.Services;

        Assert.DoesNotContain(services.GetServices<IEventConsumer>(), consumer => consumer is WebRevalidationConsumer);
        Assert.DoesNotContain(services.GetServices<IJobHandler>(), handler => handler is WebRevalidationJob);
        Assert.Null(services.GetService<IWebRevalidator>());
    }

    [Fact]
    public void The_fake_is_refused_in_production()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() =>
            Registered(ShippedSettings(), Environments.Production));

        Assert.Contains("ARC-06.3", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fake_is_refused_outside_development_unless_the_host_allows_fakes()
    {
        // ARC-06.3 (security scan 2026-12-26): the same rule as every other adapter's fake.
        var queue = ("Jobs:Queues:web-revalidate", "1");

        var refusal = Assert.Throws<InvalidOperationException>(() => Registered(Settings(queue), "Staging"));
        using var allowed = Registered(Settings(queue, ("Adapters:AllowFakes", "true")), "Staging");

        Assert.Contains("'WebRevalidator' is not allowed in Staging", refusal.Message, StringComparison.Ordinal);
        Assert.IsType<FakeWebRevalidator>(allowed.GetRequiredService<IWebRevalidator>());
    }

    [Fact]
    public async Task Without_a_provider_setting_the_fake_is_used_and_does_nothing()
    {
        using var provider = Registered(Settings(("Jobs:Queues:web-revalidate", "1")), Environments.Development);
        var revalidator = Assert.IsType<FakeWebRevalidator>(provider.GetRequiredService<IWebRevalidator>());

        await revalidator.RevalidateBranchAsync(Guid.CreateVersion7(), CancellationToken.None);
    }

    [Fact]
    public void An_unknown_provider_is_refused()
    {
        var settings = Settings((WebRevalidation.ProviderSetting, "Smoke"), ("Jobs:Queues:web-revalidate", "1"));

        Assert.Throws<NotSupportedException>(() => Registered(settings, Environments.Development));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("one")]
    public void A_worker_without_a_runner_for_the_refresh_queue_refuses_to_start(string? concurrency)
    {
        // Jobs on a queue that no runner serves are never leased (design §25; architect review of 651ff107).
        var settings = concurrency is null
            ? Settings(("Jobs:Queues:default", "1"))
            : Settings(("Jobs:Queues:web-revalidate", concurrency));

        var refusal = Assert.Throws<InvalidOperationException>(() => Registered(settings, Environments.Development));

        Assert.Contains("'web-revalidate'", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("short-secret", "Development")]
    [InlineData("local-dev-web-revalidate-secret-0123456789", "Production")]
    public void A_weak_or_local_secret_is_refused(string secret, string environment)
    {
        var settings = HttpSettings("https://web.internal", secret);

        Assert.Throws<InvalidOperationException>(() => Registered(settings, environment));
    }

    [Fact]
    public void Plain_http_is_refused_in_production_and_allowed_for_local_development()
    {
        // S-10.
        Assert.Throws<InvalidOperationException>(() =>
            Registered(HttpSettings("http://web.internal"), Environments.Production));
        using var local = Registered(HttpSettings("http://localhost:3000"), Environments.Development);

        Assert.IsType<HttpWebRevalidator>(local.GetRequiredService<IWebRevalidator>());
    }

    private static ServiceProvider Registered(IConfiguration settings, string environment)
    {
        var services = new ServiceCollection().AddLogging()
            .AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton<JobScheduler>();
        WebRevalidation.Register(services, settings, new HostingEnvironment { EnvironmentName = environment });
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    private static IConfiguration ShippedSettings() => new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"), optional: false)
        .Build();

    private static IConfiguration HttpSettings(string baseUrl, string secret = Secret) => new ConfigurationBuilder()
        .AddConfiguration(ShippedSettings())
        .AddInMemoryCollection([
            KeyValuePair.Create(WebRevalidation.ProviderSetting, (string?)WebRevalidationOptions.ProviderName),
            KeyValuePair.Create($"{WebRevalidationOptions.Section}:BaseUrl", (string?)baseUrl),
            KeyValuePair.Create($"{WebRevalidationOptions.Section}:Secret", (string?)secret)
        ])
        .Build();

    private static IConfiguration Settings(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
        .Build();

    private static JobExecution Execution(Guid branchId) => new(Guid.CreateVersion7(), WebRevalidationJob.JobTypeName,
        $$"""{"branchId":"{{branchId}}"}""", Attempt: 1, CorrelationId: null, Connection: null!, Transaction: null!);

    private async Task DeliverAsync(string eventType, Guid aggregateId)
    {
        var consumer = new WebRevalidationConsumer(new JobScheduler(new UuidV7Generator(), new SystemClock()));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await consumer.HandleAsync(new EventDelivery(new IntegrationEvent(Guid.CreateVersion7(), eventType, 1,
            ProviderEvents.Module, aggregateId, DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null,
            ActorUserId: null, "{}"), connection, transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<List<QueuedJob>> JobsForAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<QueuedJob>("""
            SELECT queue, type, dedup_key AS dedupKey, status FROM platform.jobs
            WHERE type = @type AND payload ->> 'branchId' = @branchId
            """, new { type = WebRevalidationJob.JobTypeName, branchId = branchId.ToString() })).AsList();
    }

    private sealed record QueuedJob
    {
        public string Queue { get; init; } = "";
        public string Type { get; init; } = "";
        public string? DedupKey { get; init; }
        public string Status { get; init; } = "";
    }

    /// <summary>Records the branches asked for; can fail, after running an action.</summary>
    private sealed class RecordingRevalidator : IWebRevalidator
    {
        public List<Guid> Branches { get; } = [];

        public Exception? Failure { get; init; }

        public Action? BeforeFailing { get; init; }

        public Task RevalidateBranchAsync(Guid branchId, CancellationToken ct)
        {
            Branches.Add(branchId);
            if (Failure is null) return Task.CompletedTask;
            BeforeFailing?.Invoke();
            return Task.FromException(Failure);
        }
    }
}
